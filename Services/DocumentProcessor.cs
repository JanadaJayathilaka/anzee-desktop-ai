using LocalPrivateAIChat.Entities;
using LocalPrivateAIChat.Services.Extractors;

namespace LocalPrivateAIChat.Services;

public class DocumentProcessor
{
    private readonly List<IDocumentExtractor> _extractors;

    public DocumentProcessor()
    {
        _extractors =
        [
            new PdfExtractor(),
            new WordExtractor(),
            new ExcelExtractor(),
            new TextExtractor()
        ];
    }

    private IDocumentExtractor GetExtractor(string extension)
    {
        var extractor =
            _extractors.FirstOrDefault(x => x.CanHandle(extension));

        if (extractor == null)
        {
            throw new Exception($"No extractor for {extension}");
        }

        return extractor;
    }

    public async Task<string> Extract(Document document)
    {
        var extractor = GetExtractor(document.Extension);

        return await extractor.ExtractText(document.FilePath);
    }


    public async Task<List<DocumentChunk>> IndexDocument(
    Document document,
    ChunkService chunkService)
{
    var text = await Extract(document);

    return chunkService.Split(
        document.Id,
        text);
}
}