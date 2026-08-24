using LocalPrivateAIChat.Entities;

namespace LocalPrivateAIChat.Services;

public class ChunkService
{
    public List<DocumentChunk> Split(
        int documentId,
        string text,
        int chunkSize = 800,
        int overlap = 100)
    {
        var chunks = new List<DocumentChunk>();

        if (string.IsNullOrWhiteSpace(text))
            return chunks;

        text = text.Replace("\r", "");

        int start = 0;
        int index = 0;

        while (start < text.Length)
        {
            int length = Math.Min(chunkSize, text.Length - start);

            var chunkText = text.Substring(start, length);

            chunks.Add(new DocumentChunk
            {
                DocumentId = documentId,
                ChunkIndex = index,
                PageNumber = 1, // We'll improve this later
                Text = chunkText,
                CreatedAt = DateTime.UtcNow
            });

            index++;
            start += chunkSize - overlap;
        }

        return chunks;
    }
}