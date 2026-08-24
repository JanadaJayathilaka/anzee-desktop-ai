namespace LocalPrivateAIChat.Models;

public class CreateSessionRequest
{
    public string Title { get; set; } = "";

    public DateTime? CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }
}

public class CreateUserMessageRequest
{
    public string Content { get; set; } = "";

    public string Sender { get; set; } = "user";
}

public class CreateAiResponseRequest
{
    public int UserMessageId { get; set; }

    public string ModelName { get; set; } = "";

    public string Content { get; set; } = "";
}
