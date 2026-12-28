namespace LocalPrivateAIChat.Services.Extractors;

public class TextExtractor : IDocumentExtractor
{
    public bool CanHandle(string extension)
    {
        extension = extension.ToLowerInvariant();

        return extension == ".txt"
            || extension == ".md"
            || extension == ".csv";
    }

    public async Task<string> ExtractText(string filePath)
    {
        return await File.ReadAllTextAsync(filePath);
    }
}