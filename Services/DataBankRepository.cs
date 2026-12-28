using Dapper;
using LocalPrivateAIChat.Database;
using LocalPrivateAIChat.Entities;

namespace LocalPrivateAIChat.Services;

public class DataBankRepository
{
    private readonly ChatDatabase _database;

    public DataBankRepository(ChatDatabase database)
    {
        _database = database;
    }

    // -------------------------------------------------------
    // Read
    // -------------------------------------------------------

    public async Task<List<DataBankItem>> GetAllItems()
    {
        using var db = _database.OpenConnection();

        var items = await db.QueryAsync<DataBankItem>(
            @"SELECT * FROM DataBankItems ORDER BY ParentId, Id");

        return items.ToList();
    }

    public async Task<DataBankItem?> GetItem(int id)
    {
        using var db = _database.OpenConnection();

        return await db.QueryFirstOrDefaultAsync<DataBankItem>(
            @"SELECT * FROM DataBankItems WHERE Id = @Id",
            new { Id = id });
    }

    // -------------------------------------------------------
    // Create
    // -------------------------------------------------------

    public async Task<DataBankItem> AddItem(DataBankItem item)
    {
        using var db = _database.OpenConnection();

        var id = await db.ExecuteScalarAsync<long>(
            @"INSERT INTO DataBankItems
              (Name, Path, ParentId, Type, FileExtension, FileSize, MyRef, AttachedBy, IsSession, IsRestored, AttachedOn)
              VALUES
              (@Name, @Path, @ParentId, @Type, @FileExtension, @FileSize, @MyRef, @AttachedBy, @IsSession, @IsRestored, @AttachedOn);
              SELECT last_insert_rowid();",
            item);

        item.Id = (int)id;
        return item;
    }

    // -------------------------------------------------------
    // Update
    // -------------------------------------------------------

    public async Task UpdateItem(DataBankItem item)
    {
        using var db = _database.OpenConnection();

        await db.ExecuteAsync(
            @"UPDATE DataBankItems
              SET Name       = @Name,
                  MyRef      = @MyRef,
                  AttachedBy = @AttachedBy,
                  IsSession  = @IsSession,
                  IsRestored = @IsRestored
              WHERE Id = @Id",
            item);
    }

    public async Task SetItemRestored(int id, bool isRestored)
    {
        using var db = _database.OpenConnection();

        await db.ExecuteAsync(
            @"UPDATE DataBankItems
              SET IsRestored = @IsRestored
              WHERE Id = @Id",
            new { Id = id, IsRestored = isRestored ? 1 : 0 });
    }

    // -------------------------------------------------------
    // Delete
    // -------------------------------------------------------

    /// <summary>
    /// Deletes the item with the given id and all its descendants.
    /// Returns the list of file paths so the caller can clean up the filesystem.
    /// </summary>
    public async Task<List<string>> DeleteWithChildren(int id)
    {
        using var db = _database.OpenConnection();

        // Collect all descendant IDs recursively using a CTE
        var allIds = (await db.QueryAsync<int>(
            @"WITH RECURSIVE Descendants(Id) AS
              (
                  SELECT Id FROM DataBankItems WHERE Id = @Id
                  UNION ALL
                  SELECT c.Id
                  FROM   DataBankItems c
                  INNER JOIN Descendants d ON c.ParentId = d.Id
              )
              SELECT Id FROM Descendants;",
            new { Id = id })).ToList();

        // Collect paths before deleting so we can clean up the filesystem
        var paths = new List<string>();
        if (allIds.Count > 0)
        {
            var inClause = string.Join(",", allIds);
            var storedPaths = await db.QueryAsync<string>(
                $"SELECT Path FROM DataBankItems WHERE Id IN ({inClause}) AND Path <> ''");
            paths.AddRange(storedPaths);

            await db.ExecuteAsync(
                $"DELETE FROM DataBankItems WHERE Id IN ({inClause})");
        }

        return paths;
    }

    // -------------------------------------------------------
    // Seed
    // -------------------------------------------------------

    /// <summary>
    /// Inserts the Sessions root folder if the table has no root entry yet.
    /// </summary>
    public async Task EnsureRootExists()
    {
        using var db = _database.OpenConnection();

        await db.ExecuteAsync(
            "UPDATE DataBankItems SET Name = 'Sessions' WHERE ParentId = 0 AND Name = 'Root'");

        var count = await db.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM DataBankItems WHERE ParentId = 0 AND Name = 'Sessions'");

        if (count == 0)
        {
            await db.ExecuteAsync(
                @"INSERT INTO DataBankItems
                  (Name, Path, ParentId, Type, FileExtension, FileSize, MyRef, AttachedBy, IsSession, AttachedOn)
                  VALUES
                  ('Sessions', '', 0, 'Folder', '', '', '', 'System', 0, @AttachedOn)",
                new { AttachedOn = DateTime.UtcNow.ToString("yyyy-MM-dd") });
        }
    }
}
