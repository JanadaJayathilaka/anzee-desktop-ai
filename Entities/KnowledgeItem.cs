namespace LocalPrivateAIChat.Entities;

public class KnowledgeItem
{
    public int Id { get; set; }


    public string Question { get; set; } = "";

    public string Answer { get; set; } = "";

    public string Keywords { get; set; } = "";

    public int Score { get; set; }

    public int HitCount { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public DateTime? LastUsed { get; set; }
}
