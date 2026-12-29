namespace LocalPrivateAIChat.Entities;

public class ChatConversationItem
{
    public int Id { get; set; }

    public int SessionId { get; set; }

    public string Question { get; set; } = "";

    public string? Answer { get; set; }

    public string? Model { get; set; }

    public DateTime? Timestamp { get; set; }

    public DateTime? AnswerTimestamp { get; set; }

    public List<ChatResponseItem>? Responses { get; set; }

    public List<Document> Documents { get; set; } = new();

    public List<ImageAttachment> Images { get; set; } = new();
}

public class ChatResponseItem
{
    public string Model { get; set; } = "";

    public string Answer { get; set; } = "";

    public DateTime? CreatedAt { get; set; }
}
