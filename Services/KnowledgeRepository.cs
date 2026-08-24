using System.Text.RegularExpressions;
using Dapper;
using LocalPrivateAIChat.Database;
using LocalPrivateAIChat.Entities;

namespace LocalPrivateAIChat.Services;

public class KnowledgeRepository
{
    private readonly ChatDatabase _database;
    private readonly KeywordExtractor _keywordExtractor;

    public KnowledgeRepository(
        ChatDatabase database,
        KeywordExtractor keywordExtractor)
    {
        _database = database;
        _keywordExtractor = keywordExtractor;
    }

    public async Task Add(KnowledgeItem item)
    {
        using var db = _database.OpenConnection();

        const string sql = @"
            INSERT INTO KnowledgeBase
            (
                
                Question,
                Answer,
                Keywords,
                Score,
                HitCount,
                CreatedAt,
                UpdatedAt,
                LastUsed
            )
            VALUES
            (
                
                @Question,
                @Answer,
                @Keywords,
                @Score,
                @HitCount,
                @CreatedAt,
                @UpdatedAt,
                @LastUsed
            );";

        await db.ExecuteAsync(sql, item);
    }

    public async Task SaveOrUpdateAsync(string question, string answer)
{
    if (string.IsNullOrWhiteSpace(question) || string.IsNullOrWhiteSpace(answer))
    {
        return;
    }

    // Strip any HTML markup (e.g. <p>...</p>) before it enters the knowledge base,
    // so it never leaks into stored context or gets echoed back by the model.
    question = StripHtml(question);
    answer = StripHtml(answer);

    var existing = await FindDuplicate(question);

    if (existing != null)
    {
        return;
    }

    var item = new KnowledgeItem
    {
        Question = question.Trim(),
        Answer = answer.Trim(),
        Keywords = string.Join(",", _keywordExtractor.Extract(question, answer)),
        Score = 1,
        HitCount = 1,
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow,
        LastUsed = DateTime.UtcNow
    };

    await Add(item);
}

private static string StripHtml(string value)
{
    if (string.IsNullOrWhiteSpace(value))
        return value;

    // Remove tags
    var noTags = Regex.Replace(value, "<.*?>", " ");

    // Collapse whitespace left behind by removed tags
    var collapsed = Regex.Replace(noTags, @"\s+", " ").Trim();

    return collapsed;
}

    public async Task<List<KnowledgeItem>> GetAll()
    {
        using var db = _database.OpenConnection();

        const string sql = @"
            SELECT *
            FROM KnowledgeBase
            ORDER BY UpdatedAt DESC;";

        var items =
            await db.QueryAsync<KnowledgeItem>(sql);

        return items.ToList();
    }

public async Task<List<KnowledgeItem>> FindRelevantAsync(string question, int limit = 3)
{
    if (string.IsNullOrWhiteSpace(question))
        return new();

    var questionKeywords = _keywordExtractor.Extract(question, string.Empty);

    if (questionKeywords.Count == 0)
        return new();

    var items = await GetAll();

    var matches = new List<(KnowledgeItem Item, int Score, double Ratio)>();

    const double relevanceThreshold = 0.4; // tune this

    foreach (var item in items)
    {
        var itemKeywords = ParseKeywords(item.Keywords);

        if (itemKeywords.Count == 0)
            continue;

        int score = questionKeywords.Count(keyword =>
            itemKeywords.Contains(keyword, StringComparer.OrdinalIgnoreCase));

        if (score == 0)
            continue;

        // Ratio relative to the smaller keyword set avoids penalizing
        // short questions against long stored answers (or vice versa).
        double ratio = (double)score / Math.Min(questionKeywords.Count, itemKeywords.Count);

        if (ratio < relevanceThreshold)
            continue;

        matches.Add((item, score, ratio));
    }

    return matches
        .OrderByDescending(x => x.Ratio)
        .ThenByDescending(x => x.Score)
        .ThenByDescending(x => x.Item.UpdatedAt)
        .Take(limit)
        .Select(x => x.Item)
        .ToList();
}

public async Task<string> BuildContextPromptAsync(string question, int limit = 3)
{
    var relevantItems = await FindRelevantAsync(question, limit);
    Console.WriteLine("Relevant Items:");

    foreach (var item in relevantItems)
    {
        Console.WriteLine(item.Question);
    }
    if (relevantItems.Count == 0)
    {
        return string.Empty;
    }

    var contextLines = relevantItems
        .Select(item => $"""Question:{StripHtml(item.Question)}  Answer:{StripHtml(item.Answer)}""") 
        .ToList();

    return "Relevant remembered context:\n" + string.Join("\n", contextLines) + "\nUse this context only when it helps answer the current question.";
}

    private static int CalculateScore(
        List<string> questionKeywords,
        List<string> itemKeywords)
    {
        int score = 0;

        foreach (var keyword in questionKeywords)
        {
            if (itemKeywords.Contains(keyword))
            {
                score++;
            }
        }

        return score;
    }

    private static List<string> ParseKeywords(string value)
    {
        return value
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Trim())
            .Where(x => x.Length > 0)
            .ToList();
    }

    private static List<string> ExtractRelevantSentences(string text, List<string> keywords, int maxSentences)
{
    if (string.IsNullOrWhiteSpace(text))
        return new List<string>();

    var sentences = Regex.Split(text, @"(?<=[.!?])\s+")
        .Select(x => x.Trim())
        .Where(x => x.Length > 8)
        .ToList();

    if (sentences.Count == 0)
        return new List<string> { text.Trim() };

    if (keywords.Count == 0)
        return sentences.Take(maxSentences).ToList();

    // How many sentences each keyword appears in — rarer keywords are more specific/decisive.
    var keywordDocFrequency = keywords.ToDictionary(
        k => k,
        k => sentences.Count(s => s.Contains(k, StringComparison.OrdinalIgnoreCase)));

    var scored = sentences
        .Select((sentence, index) => new
        {
            Sentence = sentence,
            Index = index,
            // Rarer keyword matches contribute more weight (1 / frequency).
            Weight = keywords
                .Where(k => sentence.Contains(k, StringComparison.OrdinalIgnoreCase))
                .Sum(k => 1.0 / keywordDocFrequency[k])
        })
        .Where(x => x.Weight > 0)
        .OrderByDescending(x => x.Weight)
        .ThenBy(x => x.Index)
        .ToList();

    return scored.Count > 0
        ? scored.Take(maxSentences).Select(x => x.Sentence).ToList()
        : sentences.Take(maxSentences).ToList();
}

public async Task<KnowledgeItem?> FindDuplicate(string question)
{
    var questionKeywords = _keywordExtractor.Extract(question, string.Empty);

    if (questionKeywords.Count == 0)
    {
        return null;
    }

    var items = await GetAll();

    // Threshold 1: question-to-question phrasing check.
    const double questionThreshold = 0.7;

    // Threshold 2: combined (question+answer) check, high bar.
    const double combinedThreshold = 0.85;

    KnowledgeItem? best = null;
    double bestRatio = 0;
    bool bestFromCombinedCheck = false;

    var combinedQuestionKeywords = _keywordExtractor.Extract(question, string.Empty);

    foreach (var item in items)
    {
        // ---- Check 1: question vs question ----
        var itemQuestionKeywords = _keywordExtractor.Extract(item.Question, string.Empty);

        if (itemQuestionKeywords.Count > 0)
        {
            int qScore = questionKeywords.Count(keyword =>
                itemQuestionKeywords.Contains(keyword, StringComparer.OrdinalIgnoreCase));

            if (qScore > 0)
            {
                double qRatio = (double)qScore / questionKeywords.Count;

                if (qRatio >= questionThreshold && qRatio > bestRatio)
                {
                    best = item;
                    bestRatio = qRatio;
                    bestFromCombinedCheck = false;
                }
            }
        }

        // ---- Check 2: question vs item's combined (question+answer) keywords ----
        var itemCombinedKeywords = ParseKeywords(item.Keywords);

        if (itemCombinedKeywords.Count > 0)
        {
            int cScore = combinedQuestionKeywords.Count(keyword =>
                itemCombinedKeywords.Contains(keyword, StringComparer.OrdinalIgnoreCase));

            if (cScore > 0)
            {
                double cRatio = (double)cScore / Math.Min(combinedQuestionKeywords.Count, itemCombinedKeywords.Count);

                if (cRatio >= combinedThreshold && cRatio > bestRatio)
                {
                    best = item;
                    bestRatio = cRatio;
                    bestFromCombinedCheck = true;
                }
            }
        }
    }

    if (best != null)
    {
        var matchType = bestFromCombinedCheck ? "combined" : "question";
        Console.WriteLine($"Duplicate topic found: {best.Question} (ratio: {bestRatio:F2}, match type: {matchType})");
    }

    return best;
}


}
