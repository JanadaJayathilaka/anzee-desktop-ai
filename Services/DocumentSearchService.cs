using LocalPrivateAIChat.Entities;

namespace LocalPrivateAIChat.Services;

public class DocumentSearchService
{
    private readonly DocumentRepository _repository;

    public DocumentSearchService(DocumentRepository repository)
    {
        _repository = repository;
    }

    public async Task<List<DocumentChunk>> Search(
    int sessionId,
    string question,
    int top = 5)
{
    var words = question
        .ToLower()
        .Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Distinct()
        .ToList();

    var chunks =
        await _repository.GetChunksForSession(sessionId);

    var scored = chunks
        .Select(chunk => new
        {
            Chunk = chunk,
            Score = words.Count(word =>
                chunk.Text.Contains(
                    word,
                    StringComparison.OrdinalIgnoreCase))
        })
        .Where(x => x.Score > 0)
        .OrderByDescending(x => x.Score)
        .Take(top)
        .Select(x => x.Chunk)
        .ToList();

    return scored;
}
}