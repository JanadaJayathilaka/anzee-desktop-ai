namespace LocalPrivateAIChat.Entities;

public record ExportSessionRequest(int? TargetFolderId, string? Title, string? Description, string? UserName = null);
