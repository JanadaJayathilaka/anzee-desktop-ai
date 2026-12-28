using System.Text;
using UglyToad.PdfPig;

namespace LocalPrivateAIChat.Services.Extractors;

public class PdfExtractor : IDocumentExtractor
{
    public bool CanHandle(string extension)
    {
        return extension.Equals(".pdf",
            StringComparison.OrdinalIgnoreCase);
    }

    public Task<string> ExtractText(string filePath)
    {
        var sb = new StringBuilder();

        using var pdf =
            PdfDocument.Open(filePath);

        foreach (var page in pdf.GetPages())
        {
            sb.AppendLine(page.Text);
        }

        return Task.FromResult(sb.ToString());
    }
}