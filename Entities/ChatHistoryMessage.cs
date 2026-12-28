namespace LocalPrivateAIChat.Entities;

public class ChatHistoryMessage
{
    public int Id { get; set; }

    public int SessionId { get; set; }

    public int? ParentId { get; set; }

    public string Role { get; set; } = "";

    public string? ModelName { get; set; }

    public string Content { get; set; } = "";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}