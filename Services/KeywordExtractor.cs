namespace LocalPrivateAIChat.Services;

public class KeywordExtractor
{
  private static readonly HashSet<string> IgnoreWords = new(StringComparer.OrdinalIgnoreCase)
{
    // Common stop words
    "the","this","that","there","have","will","with","your",
    "about","what","when","where","which","from","into",
    "because","would","could","should","using","use","used",
    "also","very","been","being","they","them","their",
    "then","than","does","dont","don't","cant","cannot",
    "how","why","who","for","and","are","you","has","had",
    "was","were","our","out","its","it's","get","set",
    "his","her","hers","he","she","him","himself","herself",
    "my","me","mine","myself","we","us","ours","ourselves",
    "theirs","themselves","itself","whoever","whatever",
    "these","those","some","any","each","every","other","another",
    "such","same",

    // Question / instruction words
    "explain",
    "describe",
    "tell",
    "give",
    "show",
    "provide",
    "list",
    "write",
    "create",
    "generate",
    "find",
    "search",
    "define",
    "meaning",
    "information",
    "details",
    "detail",
    "overview",
    "introduction",
    "specification",
    "specifications",
    "example",
    "examples",
    "sample",
    "please",
    "can",
    "may",
    "need",
    "want",
    
"similar",
"simmilar",
"called",
"call",
"known"
};

    public List<string> Extract(string question, string answer)
    {
        var text = (question + " " + answer).ToLowerInvariant();

        foreach (var c in text.Where(c => !char.IsLetterOrDigit(c) && !char.IsWhiteSpace(c)).Distinct())
        {
            text = text.Replace(c, ' ');
        }

        return text
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(word => word.Length > 2)
            .Where(word => !IgnoreWords.Contains(word))
            .Distinct()
            .ToList();
    }
}
