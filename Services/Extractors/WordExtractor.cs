using DocumentFormat.OpenXml.Packaging;

namespace LocalPrivateAIChat.Services.Extractors;

public class WordExtractor : IDocumentExtractor
{
    public bool CanHandle(string extension)
    {
        return extension.Equals(".docx",
            StringComparison.OrdinalIgnoreCase);
    }

    public Task<string> ExtractText(string filePath)
    {
        using var document =
            WordprocessingDocument.Open(filePath, false);

        var text =
            document.MainDocumentPart?
            .Document?
            .Body?
            .InnerText ?? "";

        return Task.FromResult(text);
    }
}