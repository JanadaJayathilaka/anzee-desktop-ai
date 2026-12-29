using System.Data;
using Dapper;
using LocalPrivateAIChat.Database;
using LocalPrivateAIChat.Entities;

namespace LocalPrivateAIChat.Services;



public class ChatRepository
{
    private readonly ChatDatabase _database;
    private readonly DocumentRepository _documentRepository;

    public ChatRepository(
     ChatDatabase database,
     DocumentRepository documentRepository)
    {
        _database = database;
        _documentRepository = documentRepository;
    }

    public async Task<ChatSession> CreateSession(ChatSession session)
    {
        using var db = _database.OpenConnection();


        var id = await db.ExecuteScalarAsync<long>(
            @"
        INSERT INTO Sessions
        (
            Title,
            Description,
            CreatedAt,
            UpdatedAt
        )
        VALUES
        (
            @Title,
            @Description,
            @CreatedAt,
            @UpdatedAt
        );

        SELECT last_insert_rowid();
        ",
            session);

        session.Id = (int)id;

        return session;
    }

    public async Task<ChatSession> EnsureSessionAsync(int sessionId)
    {
        if (sessionId <= 0)
        {
            throw new ArgumentException("Invalid session id.", nameof(sessionId));
        }

        var session = new ChatSession
        {
            Id = sessionId,
            Title = "Untitled Chat",
            Description = "",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        await CreateSession(session);
        return session;
    }

    public async Task<List<ChatSession>> GetSessions()
    {
        using var db = _database.OpenConnection();

        const string sql = @"
        SELECT Id, Title, Description, CreatedAt, UpdatedAt, Exported
        FROM Sessions
        WHERE Exported = 1
        ORDER BY UpdatedAt DESC;";

        var result = await db.QueryAsync<ChatSession>(sql);

        return result.ToList();
    }



    public async Task SetSessionExported(int sessionId, bool exported)
    {
        using var db = _database.OpenConnection();

        await db.ExecuteAsync(
            """
        UPDATE Sessions
        SET Exported = @Exported
        WHERE Id = @Id
        """,
            new
            {
                Id = sessionId,
                Exported = exported ? 1 : 0
            });
    }


    public async Task<ChatSession?> GetSession(int sessionId)
    {
        using var db = _database.OpenConnection();

        const string sql = @"
        SELECT Id, Title, Description, CreatedAt, UpdatedAt, Exported
        FROM Sessions
        WHERE Id = @Id
        LIMIT 1;";

        return await db.QuerySingleOrDefaultAsync<ChatSession>(
            sql,
            new { Id = sessionId });
    }

    public async Task UpdateSession(int sessionId, string? title = null, string? description = null)
    {
        using var db = _database.OpenConnection();

        var existing = await GetSession(sessionId);
        if (existing == null) return;

        var newTitle = title != null ? title : existing.Title;
        var newDescription = description != null ? description : existing.Description;

        const string sql = @"
            UPDATE Sessions
            SET
                Title = @Title,
                Description = @Description,
                UpdatedAt = @UpdatedAt
            WHERE
                Id = @Id;";

        await db.ExecuteAsync(sql, new
        {
            Id = sessionId,
            Title = newTitle,
            Description = newDescription,
            UpdatedAt = DateTime.UtcNow
        });
    }

    public async Task RenameSession(int sessionId, string title)
    {
        await UpdateSession(sessionId, title: title);
    }

    public async Task DeleteSession(int sessionId)
    {
        using var db = _database.OpenConnection();

        await db.ExecuteAsync(
            "DELETE FROM AiResponses WHERE SessionId=@SessionId",
            new { SessionId = sessionId });

        await db.ExecuteAsync(
            "DELETE FROM UserMessages WHERE SessionId=@SessionId",
            new { SessionId = sessionId });

        await db.ExecuteAsync(
            "DELETE FROM Sessions WHERE Id=@Id",
            new { Id = sessionId });
    }

    public async Task<ChatHistoryMessage> AddUserMessage(int sessionId, string content, string sender = "user")
    {
        // await EnsureSessionAsync(sessionId);

        var message = new ChatHistoryMessage
        {
            // Id = Guid.NewGuid().ToString(),
            SessionId = sessionId,
            Role = sender,
            Content = content,
            CreatedAt = DateTime.UtcNow
        };

        using var db = _database.OpenConnection();
        using var transaction = db.BeginTransaction();

        var id = await db.ExecuteScalarAsync<long>(
    @"
    INSERT INTO UserMessages
    (
        SessionId,
        Sender,
        Content,
        CreatedAt
    )
    VALUES
    (
        @SessionId,
        @Sender,
        @Content,
        @CreatedAt
    );

    SELECT last_insert_rowid();
    ",
    new
    {
        SessionId = message.SessionId,
        Sender = sender,
        Content = message.Content,
        CreatedAt = message.CreatedAt
    },
    transaction);


        message.Id = (int)id;
        await UpdateSessionTimestampAsync(db, transaction, sessionId);

        transaction.Commit();

        return message;

    }


    public async Task<ChatHistoryMessage> AddAiResponse(int sessionId, int userMessageId, string modelName, string content)
    {
        // await EnsureSessionAsync(sessionId);

        var message = new ChatHistoryMessage
        {
            // Id = Guid.NewGuid().ToString(),
            SessionId = sessionId,
            ParentId = userMessageId,
            Role = "assistant",
            ModelName = modelName,
            Content = content,
            CreatedAt = DateTime.UtcNow
        };

        using var db = _database.OpenConnection();
        using var transaction = db.BeginTransaction();

        await db.ExecuteAsync(@"
            INSERT OR IGNORE INTO Models
            (
                
                Name,
                Path,
                CreatedAt,
                IsActive
            )
            VALUES
            (
               
                @Name,
                NULL,
                @CreatedAt,
                0
            );",
            new
            {
                // Id = Guid.NewGuid().ToString(),
                Name = modelName,
                CreatedAt = DateTime.UtcNow
            },
            transaction);

        var id = await db.ExecuteScalarAsync<long>(
    @"
    INSERT INTO AiResponses
    (
        SessionId,
        UserMessageId,
        ModelName,
        Content,
        CreatedAt
    )
    VALUES
    (
        @SessionId,
        @UserMessageId,
        @ModelName,
        @Content,
        @CreatedAt
    );

    SELECT last_insert_rowid();
    ",
    new
    {
        SessionId = message.SessionId,
        UserMessageId = userMessageId,
        ModelName = modelName,
        Content = message.Content,
        CreatedAt = message.CreatedAt
    },
    transaction);


        message.Id = (int)id;
        await UpdateSessionTimestampAsync(db, transaction, sessionId);

        transaction.Commit();

        return message;

    }

    public async Task<ChatHistoryMessage> AddMessage(ChatHistoryMessage message)
    {
        if (string.Equals(message.Role, "assistant", StringComparison.OrdinalIgnoreCase))
        {
            if (message.ParentId == null)
            {
                throw new ArgumentException("ParentId is required for an AI response.");
            }

            return await AddAiResponse(
                message.SessionId,
                message.ParentId.Value,
                message.ModelName ?? "Assistant",
                message.Content);
        }

        return await AddUserMessage(
            message.SessionId,
            message.Content,
            message.Role);
    }

    public async Task<List<ChatConversationItem>> GetConversation(int sessionId)
    {
        using var db = _database.OpenConnection();

        const string userMessagesSql = @"
            SELECT Id, SessionId, Sender, Content, CreatedAt
            FROM UserMessages
            WHERE SessionId=@SessionId
            ORDER BY CreatedAt;";

        var userMessages = (await db.QueryAsync<DbUserMessage>(userMessagesSql, new { SessionId = sessionId })).ToList();

        var result = new List<ChatConversationItem>();

        foreach (var userMessage in userMessages)
        {
            var aiResponses = (await db.QueryAsync<DbAiResponse>(@"
                SELECT Id, SessionId, UserMessageId, ModelName, Content, CreatedAt
                FROM AiResponses
                WHERE UserMessageId=@UserMessageId
                ORDER BY CreatedAt;",
                new { UserMessageId = userMessage.Id })).ToList();

            var item = new ChatConversationItem
            {
                Id = userMessage.Id,
                SessionId = userMessage.SessionId,
                Question = userMessage.Content,
                Timestamp = userMessage.CreatedAt
            };

            item.Documents =
await _documentRepository.GetDocumentsForMessage(
    userMessage.Id);

            item.Images =
                await _documentRepository.GetImagesForMessage(
                    userMessage.Id);

            if (aiResponses.Count == 1)
            {
                item.Answer = aiResponses[0].Content;
                item.Model = aiResponses[0].ModelName;
                item.AnswerTimestamp = aiResponses[0].CreatedAt;
            }
            else if (aiResponses.Count > 1)
            {
                item.Responses = aiResponses
                    .Select(response => new ChatResponseItem
                    {
                        Model = response.ModelName,
                        Answer = response.Content,
                        CreatedAt = response.CreatedAt
                    })
                    .ToList();
            }

            result.Add(item);
        }

        return result;
    }

    private static async Task UpdateSessionTimestampAsync(IDbConnection db, IDbTransaction transaction, int sessionId)
    {
        await db.ExecuteAsync(
            @"UPDATE Sessions
              SET UpdatedAt=@UpdatedAt
              WHERE Id=@SessionId",
            new
            {
                SessionId = sessionId,
                UpdatedAt = DateTime.UtcNow
            },
            transaction);
    }

    private sealed class DbUserMessage
    {
        public int Id { get; set; }
        public int SessionId { get; set; }
        public string Sender { get; set; } = "";
        public string Content { get; set; } = "";
        public DateTime CreatedAt { get; set; }
    }

    private sealed class DbAiResponse
    {
        public int Id { get; set; }
        public int SessionId { get; set; }
        public int UserMessageId { get; set; }
        public string ModelName { get; set; } = "";
        public string Content { get; set; } = "";
        public DateTime CreatedAt { get; set; }
    }
}