namespace LocalPrivateAIChat.Entities;

public class DocumentChunk
{
    public int Id { get; set; }

    public int DocumentId { get; set; }

    public int ChunkIndex { get; set; }

    public int PageNumber { get; set; }

    public string Text { get; set; } = "";

    public DateTime CreatedAt { get; set; }

    public byte[]? Embedding { get; set; }
}