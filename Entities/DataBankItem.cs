namespace LocalPrivateAIChat.Entities;

public class DataBankItem
{
    public int Id { get; set; }

    public string Name { get; set; } = "";

    public string Path { get; set; } = "";

    public int ParentId { get; set; }

    public string Type { get; set; } = "";

    public string FileExtension { get; set; } = "";

    public string FileSize { get; set; } = "";

    public string MyRef { get; set; } = "";

    public string AttachedBy { get; set; } = "";

    public bool IsSession { get; set; } = false;

    public bool IsRestored { get; set; } = false;

    public string AttachedOn { get; set; } = DateTime.Now.ToString("yyyy-MM-dd");





}