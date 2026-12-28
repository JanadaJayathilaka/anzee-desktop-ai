namespace LocalPrivateAIChat.Entities;

public class ImageAttachment
{
    public int Id { get; set; }

    public int SessionId { get; set; }
    
    public int? UserMessageId { get; set; }

    public string FileName { get; set; } = "";

    public string StoredName { get; set; } = "";

    public string Extension { get; set; } = "";

    public string FilePath { get; set; } = "";

    public long FileSize { get; set; }

    public DateTime UploadedAt { get; set; }
}