using Dapper;
using LocalPrivateAIChat.Database;
using LocalPrivateAIChat.Entities;
using System.IO;

namespace LocalPrivateAIChat.Services;

public class DocumentRepository
{
    private readonly ChatDatabase _database;

    public DocumentRepository(ChatDatabase database)
    {
        _database = database;
    }

    // ----------------------------
    // Documents
    // ----------------------------

    public async Task<Document> AddDocument(Document document)
    {
        using var db = _database.OpenConnection();

       var id = await db.ExecuteScalarAsync<long>(
@"
INSERT INTO Documents
(
    SessionId,
    UserMessageId,
    FileName,
    StoredName,
    Extension,
    FilePath,
    FileSize,
    UploadedAt
)
VALUES
(
    @SessionId,
    @UserMessageId,
    @FileName,
    @StoredName,
    @Extension,
    @FilePath,
    @FileSize,
    @UploadedAt
);

SELECT last_insert_rowid();
",
document);

        document.Id = (int)id;

        return document;
    }

   public async Task<List<Document>> GetDocuments(int sessionId)
{
    using var db = _database.OpenConnection();

    var result = await db.QueryAsync<Document>(
        @"
        SELECT *
        FROM Documents
        WHERE SessionId=@SessionId
        ORDER BY UploadedAt DESC",
        new
        {
            SessionId = sessionId
        });

    return result.ToList();
}

    public async Task<Document?> GetDocument(int id)
    {
        using var db = _database.OpenConnection();

        return await db.QueryFirstOrDefaultAsync<Document>(
            @"SELECT *
              FROM Documents
              WHERE Id=@Id",
            new { Id = id });
    }


    public async Task<List<DocumentChunk>> GetChunksForSession(int sessionId)
{
    using var db = _database.OpenConnection();

    const string sql = @"
        SELECT dc.*
        FROM DocumentChunks dc
        INNER JOIN Documents d
            ON d.Id = dc.DocumentId
        WHERE d.SessionId = @SessionId
        ORDER BY dc.ChunkIndex;";

    var chunks =
        await db.QueryAsync<DocumentChunk>(
            sql,
            new
            {
                SessionId = sessionId
            });

    return chunks.ToList();
}

    public async Task DeleteDocument(int id)
    {
        using var db = _database.OpenConnection();

        await db.ExecuteAsync(
            "DELETE FROM Documents WHERE Id=@Id",
            new { Id = id });
    }


public async Task DeleteDocumentsForSession(int sessionId)
{
    var documents = await GetDocuments(sessionId);

   foreach (var document in documents)
{
    var folder =
        Path.GetDirectoryName(document.FilePath);

    if (Directory.Exists(folder))
    {
        Directory.Delete(folder, true);
    }
}
}

    // ----------------------------
    // Chunks
    // ----------------------------

    public async Task AddChunks(IEnumerable<DocumentChunk> chunks)
    {
        using var db = _database.OpenConnection();

        const string sql = @"
        INSERT INTO DocumentChunks
        (
            DocumentId,
            ChunkIndex,
            PageNumber,
            Text,
            Embedding,
            CreatedAt
        )
        VALUES
        (
            @DocumentId,
            @ChunkIndex,
            @PageNumber,
            @Text,
            @Embedding,
            @CreatedAt
        );";

        await db.ExecuteAsync(sql, chunks);
    }

    public async Task<List<DocumentChunk>> GetChunks(int documentId)
{
    using var db = _database.OpenConnection();

    const string sql = @"
        SELECT *
        FROM DocumentChunks
        WHERE DocumentId=@DocumentId
        ORDER BY ChunkIndex;";

    var chunks =
        await db.QueryAsync<DocumentChunk>(
            sql,
            new
            {
                DocumentId = documentId
            });

    return chunks.ToList();
}

    public async Task DeleteChunks(int documentId)
    {
        using var db = _database.OpenConnection();

        await db.ExecuteAsync(
            @"DELETE FROM DocumentChunks
              WHERE DocumentId=@DocumentId",
            new { DocumentId = documentId });
    }


public async Task SaveChunks(List<DocumentChunk> chunks)
{
    using var db = _database.OpenConnection();

    const string sql = @"
    INSERT INTO DocumentChunks
    (
        DocumentId,
        ChunkIndex,
        PageNumber,
        Text,
        Embedding,
        CreatedAt
    )
    VALUES
    (
        @DocumentId,
        @ChunkIndex,
        @PageNumber,
        @Text,
        @Embedding,
        @CreatedAt
    );";

    await db.ExecuteAsync(sql, chunks);
}


public async Task AddImage(ImageAttachment image)
{
    using var connection = _database.OpenConnection();

    const string sql = @"
INSERT INTO Images
(
    SessionId,
    UserMessageId,
    FileName,
    StoredName,
    Extension,
    FilePath,
    FileSize,
    UploadedAt
)
VALUES
(
    @SessionId,
    @UserMessageId,
    @FileName,
    @StoredName,
    @Extension,
    @FilePath,
    @FileSize,
    @UploadedAt
);
SELECT last_insert_rowid();
";

    image.Id = await connection.ExecuteScalarAsync<int>(sql, image);
}

public async Task<List<ImageAttachment>> GetImages(int sessionId)
{
    using var connection = _database.OpenConnection();

    return (await connection.QueryAsync<ImageAttachment>(
        @"SELECT *
          FROM Images
          WHERE SessionId=@sessionId",
        new { sessionId }))
        .ToList();
}

public async Task<ImageAttachment?> GetImage(int id)
{
    using var connection = _database.OpenConnection();

    return await connection.QueryFirstOrDefaultAsync<ImageAttachment>(
        @"SELECT *
          FROM Images
          WHERE Id=@id",
        new { id });
}

public async Task DeleteImage(int id)
{
    using var connection = _database.OpenConnection();

    await connection.ExecuteAsync(
        @"DELETE FROM Images
          WHERE Id=@id",
        new { id });
}



public async Task<List<Document>> GetDocumentsForMessage(int userMessageId)
{
    using var db = _database.OpenConnection();

    var documents = await db.QueryAsync<Document>(
        @"SELECT *
          FROM Documents
          WHERE UserMessageId = @UserMessageId
          ORDER BY UploadedAt",
        new
        {
            UserMessageId = userMessageId
        });

    return documents.ToList();
}

public async Task<List<ImageAttachment>> GetImagesForMessage(int userMessageId)
{
    using var db = _database.OpenConnection();

    var images = await db.QueryAsync<ImageAttachment>(
        @"SELECT *
          FROM Images
          WHERE UserMessageId = @UserMessageId
          ORDER BY UploadedAt",
        new
        {
            UserMessageId = userMessageId
        });

    return images.ToList();
}


}