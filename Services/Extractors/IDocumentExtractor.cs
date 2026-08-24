namespace LocalPrivateAIChat.Services.Extractors;

public interface IDocumentExtractor
{
    bool CanHandle(string extension);

    Task<string> ExtractText(string filePath);
}