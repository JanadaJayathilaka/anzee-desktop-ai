using System.Runtime.CompilerServices;
using Dapper;
using Microsoft.Data.Sqlite;

namespace LocalPrivateAIChat.Database;

public class ChatDatabase
{
    private readonly string _connectionString;

    // Temporary key
    // Later we'll generate this from the machine id.
    private const string DatabasePassword = "MySuperSecretPassword";

    public ChatDatabase()
    {
        var folder = Path.Combine(
            AppContext.BaseDirectory,
            "Data");

        Directory.CreateDirectory(folder);

        var databasePath = Path.Combine(folder, "chat.db");

        _connectionString = $"Data Source={databasePath}";
    }


    public SqliteConnection OpenConnection()
    {
        Console.WriteLine("Opening SQLite connection...");

        var connection = new SqliteConnection(_connectionString);

        connection.Open();

        Console.WriteLine("SQLite opened.");

        connection.Execute($"PRAGMA key='{DatabasePassword}';");
        connection.Execute("PRAGMA foreign_keys = ON;");

        Console.WriteLine("PRAGMA key executed.");

        return connection;
    }

    public void CreateTables()
    {
        using var db = OpenConnection();

        db.Execute(@"

CREATE TABLE IF NOT EXISTS Models
(
    Id          INTEGER PRIMARY KEY AUTOINCREMENT,
    Name        TEXT NOT NULL UNIQUE,
    Path        TEXT NULL,
    CreatedAt   TEXT NOT NULL,
    IsActive    INTEGER NOT NULL DEFAULT 0
);

CREATE TABLE IF NOT EXISTS Sessions
(
    Id          INTEGER PRIMARY KEY AUTOINCREMENT,
    Title       TEXT NOT NULL DEFAULT 'Untitled Chat',
    Description TEXT NOT NULL DEFAULT '',
    CreatedAt   TEXT NOT NULL,
    UpdatedAt   TEXT NOT NULL,
    Exported    INTEGER NOT NULL DEFAULT 1
);

CREATE TABLE IF NOT EXISTS UserMessages
(
    Id          INTEGER PRIMARY KEY AUTOINCREMENT,
    SessionId   INTEGER NOT NULL,
    Sender      TEXT NOT NULL DEFAULT 'user',
    Content     TEXT NOT NULL,
    CreatedAt   TEXT NOT NULL,
    FOREIGN KEY(SessionId)
        REFERENCES Sessions(Id)
        ON DELETE CASCADE
);

CREATE TABLE IF NOT EXISTS Documents
(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,

    SessionId INTEGER NOT NULL,

    UserMessageId INTEGER NULL,

    FileName TEXT NOT NULL,

    StoredName TEXT NOT NULL,

    Extension TEXT NOT NULL,

    FilePath TEXT NOT NULL,

    FileSize INTEGER NOT NULL,

    UploadedAt TEXT NOT NULL,

    FOREIGN KEY(SessionId)
        REFERENCES Sessions(Id)
        ON DELETE CASCADE,

    FOREIGN KEY(UserMessageId)
        REFERENCES UserMessages(Id)
        ON DELETE CASCADE
);


CREATE TABLE IF NOT EXISTS Images
(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,

    SessionId INTEGER NOT NULL,

    UserMessageId INTEGER NULL,

    FileName TEXT NOT NULL,

    StoredName TEXT NOT NULL,

    Extension TEXT NOT NULL,

    FilePath TEXT NOT NULL,

    FileSize INTEGER NOT NULL,

    UploadedAt TEXT NOT NULL,

    FOREIGN KEY(SessionId)
        REFERENCES Sessions(Id)
        ON DELETE CASCADE,

    FOREIGN KEY(UserMessageId)
    REFERENCES UserMessages(Id)
    ON DELETE CASCADE
);


CREATE TABLE IF NOT EXISTS DocumentChunks
(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,

    DocumentId INTEGER NOT NULL,

    ChunkIndex INTEGER NOT NULL,

    PageNumber INTEGER NOT NULL,

    Text TEXT NOT NULL,

    Embedding BLOB,

    CreatedAt TEXT NOT NULL,

    FOREIGN KEY(DocumentId)
        REFERENCES Documents(Id)
        ON DELETE CASCADE
);

CREATE INDEX IF NOT EXISTS IX_DocumentChunks_DocumentId
ON DocumentChunks(DocumentId);



CREATE TABLE IF NOT EXISTS KnowledgeBase
(
    Id              INTEGER PRIMARY KEY AUTOINCREMENT,

    Question        TEXT NOT NULL,
    Answer          TEXT NOT NULL,

    Keywords        TEXT NOT NULL,

    Score           INTEGER NOT NULL DEFAULT 1,
    HitCount        INTEGER NOT NULL DEFAULT 0,

    CreatedAt       TEXT NOT NULL,
    UpdatedAt       TEXT NOT NULL,
    LastUsed        TEXT NULL
);

CREATE INDEX IF NOT EXISTS IX_Knowledge_Keywords
ON KnowledgeBase(Keywords);




CREATE TABLE IF NOT EXISTS LicenseUsers
(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,

    RefID TEXT,
    CusId TEXT,
    Name TEXT,

    FirstName TEXT,
    LastName TEXT,
    Cname TEXT,

    Email TEXT,
    EncryptedProcId TEXT,
    UnlockKey TEXT,

    IsLicensed INTEGER,
    PaymentStatus TEXT,

    CreatedAt TEXT,
    ActivatedAt TEXT,
    UnlockKeyCreatedAt TEXT,

    PostalCode TEXT,
    ContactNum TEXT,
    State TEXT,
    Country TEXT,
    PromoCode TEXT,
    OS TEXT,
    AIEngines INTEGER,

    Street1 TEXT,
    Street2 TEXT,
    City TEXT,

    Quantity INTEGER,
    Product TEXT,
    ProductVersion TEXT,
    EmailVerified INTEGER
);






CREATE TABLE IF NOT EXISTS AiResponses
(
    Id              INTEGER PRIMARY KEY AUTOINCREMENT,
    SessionId       INTEGER NOT NULL,
    UserMessageId   INTEGER NOT NULL,
    ModelName       TEXT NOT NULL,
    Content         TEXT NOT NULL,
    CreatedAt       TEXT NOT NULL,
    FOREIGN KEY(SessionId)
        REFERENCES Sessions(Id)
        ON DELETE CASCADE,
    FOREIGN KEY(UserMessageId)
        REFERENCES UserMessages(Id)
        ON DELETE CASCADE
);

CREATE INDEX IF NOT EXISTS IX_UserMessages_SessionId ON UserMessages(SessionId, CreatedAt);
CREATE INDEX IF NOT EXISTS IX_AiResponses_UserMessageId ON AiResponses(UserMessageId, CreatedAt);
CREATE TABLE IF NOT EXISTS DataBankItems
(
    Id              INTEGER PRIMARY KEY AUTOINCREMENT,
    Name            TEXT NOT NULL DEFAULT '',
    Path            TEXT NOT NULL DEFAULT '',
    ParentId        INTEGER NOT NULL DEFAULT 0,
    Type            TEXT NOT NULL DEFAULT '',
    FileExtension   TEXT NOT NULL DEFAULT '',
    FileSize        TEXT NOT NULL DEFAULT '',
    MyRef           TEXT NOT NULL DEFAULT '',
    AttachedBy      TEXT NOT NULL DEFAULT '',
    IsSession       INTEGER NOT NULL DEFAULT 0,
    IsRestored      INTEGER NOT NULL DEFAULT 0,
    AttachedOn      TEXT NOT NULL DEFAULT ''
);

CREATE INDEX IF NOT EXISTS IX_DataBankItems_ParentId
ON DataBankItems(ParentId);

");



        try
        {
            db.Execute(
                "ALTER TABLE Sessions ADD COLUMN Exported INTEGER NOT NULL DEFAULT 1;");
        }
        catch
        {
            // Column already exists
        }

        try
        {
            db.Execute(
                "ALTER TABLE Sessions ADD COLUMN Description TEXT NOT NULL DEFAULT '';");
        }
        catch
        {
            // Column already exists
        }

        try
        {
            db.Execute(
                "ALTER TABLE Documents ADD COLUMN UserMessageId INTEGER;");
        }
        catch
        {
            // Column already exists
        }

        try
        {
            db.Execute(
                "ALTER TABLE Images ADD COLUMN UserMessageId INTEGER;");
        }
        catch
        {
            // Column already exists
        }

        try
        {
            db.Execute(@"
                CREATE TABLE IF NOT EXISTS DataBankItems
                (
                    Id              INTEGER PRIMARY KEY AUTOINCREMENT,
                    Name            TEXT NOT NULL DEFAULT '',
                    Path            TEXT NOT NULL DEFAULT '',
                    ParentId        INTEGER NOT NULL DEFAULT 0,
                    Type            TEXT NOT NULL DEFAULT '',
                    FileExtension   TEXT NOT NULL DEFAULT '',
                    FileSize        TEXT NOT NULL DEFAULT '',
                    MyRef           TEXT NOT NULL DEFAULT '',
                    AttachedBy      TEXT NOT NULL DEFAULT '',
                    IsSession       INTEGER NOT NULL DEFAULT 0,
                    AttachedOn      TEXT NOT NULL DEFAULT ''
                );
                CREATE INDEX IF NOT EXISTS IX_DataBankItems_ParentId ON DataBankItems(ParentId);
            ");
        }
        catch
        {
            // Column or table already exists
            Console.WriteLine("Column or table already exists");
        }

        try
        {
            db.Execute(
                "ALTER TABLE DataBankItems ADD COLUMN IsSession INTEGER NOT NULL DEFAULT 0;");
        }
        catch
        {
            // Column already exists
            Console.WriteLine("Column already exists");
        }

        try
        {
            db.Execute(
                "ALTER TABLE DataBankItems ADD COLUMN IsRestored INTEGER NOT NULL DEFAULT 0;");
        }
        catch
        {
            // Column already exists
            Console.WriteLine("Column already exists");
        }

        try
        {
            db.Execute(
                "UPDATE DataBankItems SET Name = 'Sessions' WHERE ParentId = 0 AND Name = 'Root';");
        }
        catch
        {
            // Table might not exist or already updated
            Console.WriteLine("Table might not exist or already updated");
        }

        try
        {
            // Heal any session items whose IsSession flag was cleared during edits
            db.Execute(
                "UPDATE DataBankItems SET IsSession = 1 WHERE (IsSession = 0 OR IsSession IS NULL) AND Type != 'Folder' AND (MyRef LIKE '%Exported session%' OR FileExtension = '.html');");
        }
        catch
        {
            // Best effort
            Console.WriteLine("Best effort");
        }

        try
        {
            var count = db.ExecuteScalar<int>(
                "SELECT COUNT(*) FROM DataBankItems WHERE ParentId = 0 AND Name = 'Sessions';");

            if (count == 0)
            {
                db.Execute(
                    @"INSERT INTO DataBankItems
                      (Name, Path, ParentId, Type, FileExtension, FileSize, MyRef, AttachedBy, IsSession, AttachedOn)
                      VALUES
                      ('Sessions', '', 0, 'Folder', '', '', '', 'System', 0, @AttachedOn);",
                    new { AttachedOn = DateTime.UtcNow.ToString("yyyy-MM-dd") });
            }
        }
        catch
        {
            // Best effort
        }
        try
        {
            // Backfill session descriptions from existing DataBank items if session description is empty
            db.Execute(@"
                UPDATE Sessions
                SET Description = (
                    SELECT TRIM(REPLACE(REPLACE(d.MyRef, '(Exported session ' || Sessions.Id || ')', ''), 'Exported session ' || Sessions.Id, ''))
                    FROM DataBankItems d
                    WHERE d.IsSession = 1 AND d.MyRef LIKE '%Exported session ' || Sessions.Id || '%'
                    LIMIT 1
                )
                WHERE (Description IS NULL OR Description = '')
                  AND EXISTS (
                    SELECT 1 FROM DataBankItems d
                    WHERE d.IsSession = 1 AND d.MyRef LIKE '%Exported session ' || Sessions.Id || '%'
                  );
            ");
        }
        catch
        {
            // Best effort
            Console.WriteLine("Best effort");
        }

        try
        {
            db.Execute("ALTER TABLE LicenseUsers ADD COLUMN RefID TEXT;");
        }
        catch { }

        try
        {
            db.Execute("ALTER TABLE LicenseUsers ADD COLUMN Name TEXT;");
        }
        catch { }

        try
        {
            db.Execute("ALTER TABLE LicenseUsers ADD COLUMN State TEXT;");
        }
        catch { }

        try
        {
            db.Execute("ALTER TABLE LicenseUsers ADD COLUMN Product TEXT;");
        }
        catch { }

        try
        {
            db.Execute("ALTER TABLE LicenseUsers ADD COLUMN ProductVersion TEXT;");
        }
        catch { }

        try
        {
            db.Execute("ALTER TABLE LicenseUsers ADD COLUMN EmailVerified INTEGER;");
        }
        catch { }

    }

}