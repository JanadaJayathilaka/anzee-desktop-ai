using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Security.Cryptography;
using System.Net.Http;
using Stripe;
using Stripe.Checkout;
using File = System.IO.File;
using LocalPrivateAIChat.Database;
using LocalPrivateAIChat.Services;
using LocalPrivateAIChat.Entities;
using LocalPrivateAIChat.Models;

// -- Check if another instance is already running on port 5055 --
try
{
    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(1));
    using var client = new HttpClient();
    var response = await client.GetAsync("http://127.0.0.1:5055/api/health", cts.Token);
    if (response.IsSuccessStatusCode)
    {
        // Already running. Resolve startup URL based on license validity.
        var licPath = Path.Combine(AppContext.BaseDirectory, "license.lic");
        bool isLicensed = File.Exists(licPath);
        if (isLicensed)
        {
            try
            {
                var base64 = File.ReadAllText(licPath).Trim();
                var decryptedProcId = CryptoService.Decrypt(base64);
                var currentProcId = CryptoService.GetProcessorId();
                isLicensed = string.Equals(decryptedProcId, currentProcId, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                isLicensed = false;
            }
        }

        var startUrl = isLicensed
            ? "http://127.0.0.1:5055"
            : "http://127.0.0.1:5055/product.html";

        Process.Start(new ProcessStartInfo
        {
            FileName = startUrl,
            UseShellExecute = true
        });

        Environment.Exit(0);
    }
}
catch
{
    // Port is free or not our application, proceed with normal startup
}

var builder = WebApplication.CreateBuilder(args);


SQLitePCL.Batteries_V2.Init();

builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Logging.AddDebug();

builder.Services.AddHttpClient("local-engine", client =>
{
    client.Timeout = TimeSpan.FromMinutes(30);
});

// ── Licensing services ───────────────────────────────────────
builder.Services.AddSingleton<DatabaseService>();
builder.Services.AddSingleton<EmailService>();
builder.Services.AddSingleton<LicenseService>();


builder.Services.AddSingleton<TitleGeneratorRunner>();
builder.Services.AddSingleton<TitleGeneratorService>();

builder.Services.AddSingleton<ChatDatabase>();
builder.Services.AddScoped<LocalLicenseRepository>();
builder.Services.AddSingleton<ChatRepository>();
builder.Services.AddSingleton<KnowledgeRepository>();
builder.Services.AddSingleton<KeywordExtractor>();
builder.Services.AddSingleton<DocumentRepository>();
builder.Services.AddSingleton<DocumentProcessor>();
builder.Services.AddSingleton<ChunkService>();
builder.Services.AddSingleton<DocumentSearchService>();
builder.Services.AddSingleton<PromptBuilder>();
builder.Services.AddSingleton<DataBankRepository>();

// ─────────────────────────────────────────────────────────────



var app = builder.Build();

try
{
    Console.WriteLine("Creating Chat Database...");

    using var scope = app.Services.CreateScope();

    var database = scope.ServiceProvider.GetRequiredService<ChatDatabase>();

    database.CreateTables();

    var dataBankRepo = scope.ServiceProvider.GetRequiredService<DataBankRepository>();
    await dataBankRepo.EnsureRootExists();

    Console.WriteLine("Database and DataBank initialized successfully.");

    Console.WriteLine("Ensuring License database schema is up-to-date...");
    var connStr = app.Configuration["LicenseDb"];
    if (!string.IsNullOrWhiteSpace(connStr))
    {
        using var conn = new Microsoft.Data.SqlClient.SqlConnection(connStr);
        await conn.OpenAsync();
        await Dapper.SqlMapper.ExecuteAsync(conn, @"
            IF NOT EXISTS (
                SELECT 1 FROM sys.columns 
                WHERE object_id = OBJECT_ID('LicenseUsers') AND name = 'UnlockKeyCreatedAt'
            )
            BEGIN
                ALTER TABLE LicenseUsers ADD UnlockKeyCreatedAt DATETIME2 NULL;
            END
        ");
        Console.WriteLine("License database schema checked and updated successfully.");
    }
}
catch (Exception ex)
{
    Console.WriteLine("DATABASE OR MIGRATION ERROR:");
    Console.WriteLine(ex);
}


static string HtmlEncode(string? value)
{
    return System.Net.WebUtility.HtmlEncode(value ?? "");
}

static string StripHtmlTags(string? html)
{
    if (string.IsNullOrWhiteSpace(html))
        return "";

    return System.Text.RegularExpressions.Regex.Replace(
        html,
        "<.*?>",
        string.Empty
    );
}

static string SanitizeFileName(string value)
{
    if (string.IsNullOrWhiteSpace(value))
        return "Chat-Export";

    foreach (var invalidChar in Path.GetInvalidFileNameChars())
    {
        value = value.Replace(invalidChar, '_');
    }

    return value;
}

var titleRunner = app.Services.GetRequiredService<TitleGeneratorRunner>();
app.Lifetime.ApplicationStopping.Register(() =>
{
    titleRunner.Stop();
});

var contentRoot = app.Environment.ContentRootPath;
var modelsDirectory = Path.Combine(contentRoot, "Models");
var settingsPath = Path.Combine(contentRoot, "engine-settings.json");
Directory.CreateDirectory(modelsDirectory);

var documentsDirectory = Path.Combine(contentRoot, "Documents");
Directory.CreateDirectory(documentsDirectory);

var imagesDirectory = Path.Combine(contentRoot, "Images");

Directory.CreateDirectory(imagesDirectory);


var dataBankDirectory = Path.Combine(contentRoot, "DataBank");
Directory.CreateDirectory(dataBankDirectory);

var sessionsDirectory = Path.Combine(dataBankDirectory,"Sessions");
Directory.CreateDirectory(sessionsDirectory);


// ================================================================
// Shared DataBank file storage helper
// ================================================================
async Task<DataBankItem> SaveDataBankFileAsync(
    DataBankRepository repository,
    Stream sourceStream,
    string fileName,
    int parentId,
    string itemName,
    string myRef = "",
    bool isSession = false,
    string? customFolderPath = null)
{
    if (string.IsNullOrWhiteSpace(fileName))
        throw new ArgumentException("File name is required.", nameof(fileName));

    if (parentId <= 0)
        throw new ArgumentException("Parent folder is required.", nameof(parentId));

    fileName = Path.GetFileName(fileName);
    var extension = Path.GetExtension(fileName).ToLowerInvariant();

    var folderPath = string.IsNullOrWhiteSpace(customFolderPath)
        ? Path.Combine(dataBankDirectory, Guid.NewGuid().ToString())
        : customFolderPath;

    Directory.CreateDirectory(folderPath);

    var fullPath = Path.Combine(folderPath, fileName);

    await using (var stream = File.Create(fullPath))
    {
        await sourceStream.CopyToAsync(stream);
    }

    var item = new DataBankItem
    {
        Name = itemName,
        Path = fullPath,
        ParentId = parentId,
        Type = extension.TrimStart('.').ToUpperInvariant(),
        FileExtension = extension,
        FileSize = new FileInfo(fullPath).Length.ToString(),
        MyRef = myRef,
        AttachedBy = Environment.MachineName,
        AttachedOn = DateTime.UtcNow.ToString("yyyy-MM-dd"),
        IsSession = isSession
    };

    return await repository.AddItem(item);
}

var engineRunner = new EngineRunner();
DateTime lastPing = DateTime.UtcNow;
var activeTabs = new System.Collections.Concurrent.ConcurrentDictionary<string, DateTime>();

app.Lifetime.ApplicationStopping.Register(() => engineRunner.Stop());

app.Use(async (context, next) =>
{
    var path = context.Request.Path.Value ?? "/";
    var lowerPath = path.ToLowerInvariant();

    // 1. Identify if this path is allowed regardless of license status
    bool isAllowed =
        lowerPath == "/product.html" ||
        lowerPath == "/register.html" ||
        lowerPath == "/register.js" ||
        lowerPath == "/payment.html" ||
        lowerPath == "/payment.js" ||
        lowerPath == "/payment-success.html" ||
        lowerPath == "/activate.html" ||
        lowerPath == "/activate.js" ||
        lowerPath == "/styles.css" ||
        lowerPath == "/favicon.ico" ||
        lowerPath.StartsWith("/images/") ||
        lowerPath == "/api/health" ||
        lowerPath == "/api/ping" ||
        lowerPath == "/api/client-disconnected" ||
        lowerPath == "/api/license/status" ||
        lowerPath == "/api/license/register" ||
        lowerPath == "/api/license/check-email" ||
        lowerPath == "/api/license/activate" ||
        lowerPath == "/api/payment/process" ||
        lowerPath == "/api/payment/create-stripe-session" ||
        lowerPath == "/api/payment/stripe-success" ||
        lowerPath == "/invoice.html" ||
        lowerPath == "/api/order/reserve-ids" ||
        lowerPath == "/api/order/complete";

    if (isAllowed)
    {
        await next();
        return;
    }

    // 2. Perform the license check
    var licenseService = context.RequestServices.GetRequiredService<LicenseService>();
    var licResult = licenseService.CheckLicense();

    if (licResult.IsValid)
    {
        await next();
        return;
    }

    // 3. Block access since the request is unlicensed
    if (lowerPath.StartsWith("/api/"))
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsJsonAsync(new
        {
            success = false,
            error = "Unlicensed",
            message = "A valid machine license is required to access this API.",
            reason = licResult.Reason,
            redirect = "/product.html"
        });
    }
    else
    {
        context.Response.Redirect("/product.html");
    }
});

app.UseDefaultFiles();
app.UseStaticFiles();


//test purpose
app.MapGet("/api/documents/{id}/text",
async (
    int id,
    DocumentRepository repository,
    DocumentProcessor processor) =>
{
    var document = await repository.GetDocument(id);

    if (document == null)
        return Results.NotFound();

    var text = await processor.Extract(document);

    return Results.Ok(new
    {
        Document = document.FileName,
        Length = text.Length,
        Preview = text.Length > 1000
            ? text[..1000]
            : text
    });
});

app.MapGet("/api/documents/{id}/chunks",
async (
    int id,
    DocumentRepository repository,
    DocumentProcessor processor,
    ChunkService chunkService) =>
{
    var document =
        await repository.GetDocument(id);

    if(document==null)
        return Results.NotFound();

    var text =
        await processor.Extract(document);

    var chunks =
        chunkService.Split(document.Id,text);

    return Results.Ok(new
    {
        Count = chunks.Count,

        Chunks = chunks
    });
});

app.MapGet("/api/documents/{id}/stored-chunks",
async (
    int id,
    DocumentRepository repository) =>
{
    var chunks =
        await repository.GetChunks(id);

    return Results.Ok(chunks);
});





app.MapGet("/api/search",
async (
    int sessionId,
    string question,
    DocumentSearchService searchService) =>
{
    var results =
        await searchService.Search(
            sessionId,
            question);

    return Results.Ok(results);
});

//end of test purposes


app.MapPost("/api/chat/session",
async (CreateSessionRequest request, ChatRepository repository) =>
{
   var session = new ChatSession
{
    Title = string.IsNullOrWhiteSpace(request.Title)
        ? ""
        : request.Title,

    CreatedAt = DateTime.UtcNow,
    UpdatedAt = DateTime.UtcNow,

    Exported = 1
};

    await repository.CreateSession(session);

    return Results.Ok(session);
});

app.MapGet("/api/chat/sessions",
async (ChatRepository repository) =>
{
    var sessions =
        await repository.GetSessions();

    return Results.Ok(sessions);
});

app.MapPost("/api/chat/session/{id}/user-message",
async (
    int id,
    CreateUserMessageRequest request,
    ChatRepository repository) =>
{
    if (string.IsNullOrWhiteSpace(request.Content))
    {
        return Results.BadRequest(new { error = "Message content is required." });
    }

    var message = await repository.AddUserMessage(id, request.Content, request.Sender);
    return Results.Ok(message);
});

app.MapPost("/api/chat/session/{id}/ai-response",
async (
    int id,
    CreateAiResponseRequest request,
    ChatRepository repository) =>

{
    if (request.UserMessageId <= 0 ||
    string.IsNullOrWhiteSpace(request.Content))


    {
        return Results.BadRequest(new { error = "User message id and response content are required." });
    }

    var response = await repository.AddAiResponse(id, request.UserMessageId, request.ModelName, request.Content);
    return Results.Ok(response);
});


app.MapPut("/api/chat/session/{id}",
async (
    int id,
    ChatSession session,
    ChatRepository repository) =>
{
    await repository.RenameSession(id, session.Title);

    return Results.Ok();
});


app.MapDelete("/api/chat/session/{id}",
async (
    int id,
    ChatRepository repository,
    DocumentRepository documentRepository) =>
{
    // Delete uploaded files
    await documentRepository.DeleteDocumentsForSession(id);

    // Delete session (database cascades everything else)
    await repository.DeleteSession(id);

    return Results.Ok();
});


app.MapPost("/api/chat/message",
async (
    ChatHistoryMessage message,
    ChatRepository repository) =>
{


    message.CreatedAt = DateTime.UtcNow;

    await repository.AddMessage(message);

    return Results.Ok(message);
});


app.MapGet("/api/chat/session/{id}/messages",
async (
    int id,
    ChatRepository repository) =>
{
    var messages =
        await repository.GetConversation(id);

    return Results.Ok(messages);
});

app.MapGet("/api/chat/session/{id}/export",
async (
    int id,
    ChatRepository repository,
    DataBankRepository dataBankRepository) =>
{
    var session = await repository.GetSession(id);

    if (session == null)
    {
        return Results.NotFound(new
        {
            error = "Session not found."
        });
    }

    var messages = await repository.GetConversation(id);

    var html = new StringBuilder();

    // =========================================================
    // HTML HEADER
    // =========================================================

    html.AppendLine("""
<!DOCTYPE html>
<html lang="en">
<head>
    <meta charset="UTF-8">
    <meta name="viewport" content="width=device-width, initial-scale=1.0">

    <title>Chat Export</title>

    <style>
        body {
            font-family: Arial, sans-serif;
            background: #ffffff;
            color: #222;
            max-width: 900px;
            margin: 40px auto;
            padding: 0 30px;
            line-height: 1.6;
        }

        .header {
            border-bottom: 1px solid #ddd;
            padding-bottom: 20px;
            margin-bottom: 30px;
        }

        .title {
            font-size: 28px;
            font-weight: 700;
            margin-bottom: 8px;
        }

        .session-info {
            color: #666;
            font-size: 13px;
        }

        .message {
            margin-bottom: 35px;
            padding-bottom: 25px;
            border-bottom: 1px solid #e5e5e5;
        }

        .user-section {
            margin-bottom: 20px;
        }

        .role {
            font-size: 13px;
            font-weight: 700;
            color: #555;
            text-transform: uppercase;
            margin-bottom: 6px;
        }

        .timestamp {
            font-size: 12px;
            color: #888;
            margin-bottom: 8px;
        }

        .content {
            white-space: pre-wrap;
            word-break: break-word;
        }

        .ai-response {
            margin-top: 20px;
            padding: 16px;
            background: #f8f8f8;
            border-radius: 8px;
        }

        .model {
            font-weight: 700;
            margin-bottom: 8px;
        }

        .attachment {
            margin-top: 12px;
            padding: 10px 12px;
            background: #f5f5f5;
            border-left: 3px solid #999;
            border-radius: 4px;
            font-size: 13px;
        }

        .attachment-name {
            font-weight: 600;
        }

        .attachment-path {
            margin-top: 4px;
            font-family: Consolas, monospace;
            font-size: 12px;
            word-break: break-all;
            color: #555;
        }
    </style>
</head>

<body>
""");

    // =========================================================
    // SESSION INFORMATION
    // =========================================================

    html.AppendLine("""
    <div class="header">
""");

    html.AppendLine(
        $"        <div class=\"title\">{HtmlEncode(session.Title)}</div>"
    );

    html.AppendLine(
        $"        <div class=\"session-info\">Session ID: {session.Id}</div>"
    );

    html.AppendLine(
        $"        <div class=\"session-info\">Created: {session.CreatedAt:yyyy-MM-dd HH:mm:ss}</div>"
    );

    html.AppendLine(
        $"        <div class=\"session-info\">Updated: {session.UpdatedAt:yyyy-MM-dd HH:mm:ss}</div>"
    );

    html.AppendLine("""
    </div>
""");

    // =========================================================
    // CONVERSATION
    // =========================================================

    foreach (var message in messages)
    {
        html.AppendLine("""
    <div class="message">
""");

        // -----------------------------------------------------
        // USER MESSAGE
        // -----------------------------------------------------

        html.AppendLine("""
        <div class="user-section">
            <div class="role">User</div>
""");

        html.AppendLine(
            $"            <div class=\"timestamp\">{message.Timestamp:yyyy-MM-dd HH:mm:ss}</div>"
        );

        html.AppendLine(
           $"            <div class=\"content\">{HtmlEncode(StripHtmlTags(message.Question))}</div>"
        );

        html.AppendLine("""
        </div>
""");

        // -----------------------------------------------------
        // DOCUMENT ATTACHMENTS
        // -----------------------------------------------------

        if (message.Documents != null &&
            message.Documents.Any())
        {
            foreach (var document in message.Documents)
            {
                html.AppendLine("""
        <div class="attachment">
            <div class="attachment-name">📄 Attachment</div>
""");

                html.AppendLine(
                    $"            <div>File: {HtmlEncode(document.FileName)}</div>"
                );

                html.AppendLine(
                    $"            <div class=\"attachment-path\">{HtmlEncode(document.FilePath)}</div>"
                );

                html.AppendLine("""
        </div>
""");
            }
        }


        // -----------------------------------------------------
// IMAGE ATTACHMENTS
// -----------------------------------------------------

if (message.Images != null &&
    message.Images.Any())
{
    foreach (var image in message.Images)
    {
        html.AppendLine("""
        <div class="attachment">
            <div class="attachment-name">🖼️ Image Attachment</div>
""");

        html.AppendLine(
            $"            <div>File: {HtmlEncode(image.FileName)}</div>"
        );

        html.AppendLine(
            $"            <div class=\"attachment-path\">{HtmlEncode(image.FilePath)}</div>"
        );

        html.AppendLine("""
        </div>
""");
    }
}

        // -----------------------------------------------------
        // SINGLE AI RESPONSE
        // -----------------------------------------------------

        if (!string.IsNullOrWhiteSpace(message.Answer))
        {
            html.AppendLine("""
        <div class="ai-response">
            <div class="role">AI Response</div>
""");

            html.AppendLine(
                $"            <div class=\"model\">Model: {HtmlEncode(message.Model)}</div>"
            );

            html.AppendLine(
                $"            <div class=\"content\">{HtmlEncode(message.Answer)}</div>"
            );

            html.AppendLine("""
        </div>
""");
        }

        // -----------------------------------------------------
        // MULTIPLE AI RESPONSES / COMPARISON
        // -----------------------------------------------------

        if (message.Responses != null &&
            message.Responses.Any())
        {
            foreach (var response in message.Responses)
            {
                html.AppendLine("""
        <div class="ai-response">
            <div class="role">AI Response</div>
""");

                html.AppendLine(
                    $"            <div class=\"model\">Model: {HtmlEncode(response.Model)}</div>"
                );

                html.AppendLine(
                    $"            <div class=\"content\">{HtmlEncode(response.Answer)}</div>"
                );

                html.AppendLine("""
        </div>
""");
            }
        }

        // -----------------------------------------------------
        // CLOSE MESSAGE
        // -----------------------------------------------------

        html.AppendLine("""
    </div>
""");
    }

    // =========================================================
    // CLOSE HTML
    // =========================================================

    html.AppendLine("""
</body>
</html>
""");

    // =========================================================
    // EXPORT SESSION
    // =========================================================

    var fileName =
        $"{SanitizeFileName(session.Title)}.html";

    var htmlContent = html.ToString();

    // =========================================================
    // 1. CREATE TEMPORARY FILE
    // =========================================================

    // This automatically uses:
    // Windows -> Windows Temp folder
    // macOS   -> macOS Temp folder
    var tempRoot = Path.GetTempPath();

    var tempFolder = Path.Combine(
        tempRoot,
        "LocalPrivateAIChat",
        "SessionExports",
        Guid.NewGuid().ToString());

    Directory.CreateDirectory(tempFolder);

    var tempFilePath = Path.Combine(
        tempFolder,
        fileName);

    await File.WriteAllTextAsync(
        tempFilePath,
        htmlContent,
        Encoding.UTF8);


    // =========================================================
    // 2. FIND / CREATE SESSIONS ROOT
    // =========================================================

    await dataBankRepository.EnsureRootExists();
    var allItems = await dataBankRepository.GetAllItems();

    var sessionsRoot = allItems.FirstOrDefault(x =>
        x.ParentId == 0 &&
        (x.Name == "Sessions" || x.Name == "Root") &&
        x.Type == "Folder");

    if (sessionsRoot == null)
    {
        sessionsRoot = await dataBankRepository.AddItem(new DataBankItem
        {
            Name = "Sessions",
            ParentId = 0,
            Type = "Folder",
            FileExtension = "",
            Path = sessionsDirectory,
            FileSize = "",
            MyRef = "",
            AttachedBy = Environment.MachineName,
            AttachedOn = DateTime.UtcNow.ToString("yyyy-MM-dd"),
            IsSession = false
        });

        allItems = await dataBankRepository.GetAllItems();
    }

    // =========================================================
    // 3. REMOVE OLD SESSION RECORD + PHYSICAL FILES
    // =========================================================

    var oldSessionItem = allItems.FirstOrDefault(x =>
        (x.ParentId == sessionsRoot.Id || x.MyRef == $"Exported session {session.Id}") &&
        x.MyRef == $"Exported session {session.Id}" &&
        x.IsSession == true);

    if (oldSessionItem != null)
    {
        var oldPaths =
            await dataBankRepository.DeleteWithChildren(oldSessionItem.Id);

        foreach (var path in oldPaths)
        {
            if (string.IsNullOrWhiteSpace(path))
                continue;

            if (File.Exists(path))
            {
                try { File.Delete(path); } catch { }
            }
        }
    }

//     // =========================================================
//     // 5. CREATE SESSION FOLDER
//     // =========================================================

//     var sessionFolderName = $"Session_{session.Id}";
//     var sessionFolderPath =
//         Path.Combine(sessionsDirectory, sessionFolderName);

//     Directory.CreateDirectory(sessionFolderPath);

//     // =========================================================
//     // 6. CREATE SESSION DATABASE RECORD
//     // =========================================================

//     var sessionItem = await dataBankRepository.AddItem(new DataBankItem
//     {
//         Name = session.Title,
//         ParentId = sessionsDataBankFolder.Id,
//         Type = "Folder",
//         FileExtension = "",
//         Path = sessionFolderPath,
//         FileSize = "",
//         MyRef = $"Session ID: {session.Id}",
//         AttachedBy = Environment.MachineName,
//         AttachedOn = DateTime.UtcNow.ToString("yyyy-MM-dd"),
//         IsSession = true
//     });

//     // =========================================================
//     // 7. SAVE HTML USING SHARED DATABANK STORAGE
//     // =========================================================

//   DataBankItem exportedFile;

// await using (var tempStream = File.OpenRead(tempFilePath))
// {
//     exportedFile = await SaveDataBankFileAsync(
//         dataBankRepository,
//         tempStream,
//         fileName,
//         sessionItem.Id,
//         SanitizeFileName(session.Title),
//         $"Exported session {session.Id}",
//         true,
//         sessionFolderPath);
// }



// =========================================================
// 5. SAVE HTML DIRECTLY INSIDE "Sessions" ROOT
// =========================================================

DataBankItem exportedFile;

await using (var tempStream = File.OpenRead(tempFilePath))
{
    exportedFile = await SaveDataBankFileAsync(
        dataBankRepository,
        tempStream,
        fileName,
        sessionsRoot.Id,
        SanitizeFileName(session.Title),
        $"Exported session {session.Id}",
        true,
        sessionsDirectory);
}



    // =========================================================
    // 8. CLEAN TEMPORARY FOLDER
    // =========================================================

    try
    {
        if (Directory.Exists(tempFolder))
            Directory.Delete(tempFolder, true);
    }
    catch
    {
        
    }

    // =========================================================
    // 9. EXPORT COMPLETED
    // =========================================================

    await repository.SetSessionExported(id, false);

    return Results.Ok(new
    {
     success = true,
     message = "Session exported successfully.",
     fileName = fileName,
     path = exportedFile.Path
    });
});



app.MapPost("/api/chat/session/{id}/restore",
async (
    int id,
    ChatRepository repository) =>
{
    var session = await repository.GetSession(id);

    if (session == null)
    {
        return Results.NotFound(new
        {
            success = false,
            message = "Session not found."
        });
    }

    await repository.SetSessionExported(id, true);

    return Results.Ok(new
    {
        success = true,
        message = "Session restored successfully."
    });
});

app.MapGet("/api/health", () =>
{
    return Results.Ok(new
    {
        status = "ok",
        privacy = "local-only",
        engine = "managed llama.cpp process",
        ollama = "not used"
    });
});

app.MapPost("/api/ping", (string? tabId) =>
{
    lastPing = DateTime.UtcNow;
    if (!string.IsNullOrEmpty(tabId))
    {
        activeTabs[tabId] = DateTime.UtcNow;
    }
    return Results.Ok();
});

// app.MapPost("/api/client-disconnected", (string? tabId) =>
// {
//     if (string.IsNullOrEmpty(tabId))
//     {
//         return Results.Ok();
//     }

//     var disconnectTime = DateTime.UtcNow;
//     _ = Task.Run(async () =>
//     {
//         await Task.Delay(4000); // 4-second grace period

//         if (activeTabs.TryGetValue(tabId, out var lastTabPing))
//         {
//             if (lastTabPing <= disconnectTime)
//             {
//                 activeTabs.TryRemove(tabId, out _);
//                 Console.WriteLine($"Removed tab {tabId} after disconnect beacon. Remaining active tabs: {activeTabs.Count}");

//                 if (activeTabs.IsEmpty)
//                 {
//                     Console.WriteLine("All client tabs disconnected. Exiting application.");
//                     engineRunner.Stop();
//                     titleRunner.Stop();
//                     Environment.Exit(0);
//                 }
//             }
//         }
//     });

//     return Results.Ok();
// });


app.MapPost("/api/client-disconnected", (string? tabId) =>
{
    if (string.IsNullOrEmpty(tabId))
    {
        return Results.Ok();
    }

    var disconnectTime = DateTime.UtcNow;
    _ = Task.Run(async () =>
    {
        await Task.Delay(8000); // grace period — generous enough for a reload's re-ping

        if (activeTabs.TryGetValue(tabId, out var lastTabPing))
        {
            if (lastTabPing <= disconnectTime)
            {
                activeTabs.TryRemove(tabId, out _);
                Console.WriteLine($"Removed tab {tabId} after disconnect beacon. Remaining active tabs: {activeTabs.Count}");

                if (activeTabs.IsEmpty)
                {
                    Console.WriteLine("All client tabs disconnected. Exiting application.");
                    engineRunner.Stop();
                    titleRunner.Stop();
                    Environment.Exit(0);
                }
            }
        }
    });

    return Results.Ok();
});

app.MapGet("/api/engine/config", () =>
{
    var config = LoadConfig();
    return Results.Ok(new
    {
        config,
        status = engineRunner.GetStatus(config),
        modelsPath = modelsDirectory
    });
});

app.MapPost("/api/engine/config", async (EngineConfig config, CancellationToken cancellationToken) =>
{
    var cleanConfig = config with
    {
        EnginePath = config.EnginePath.Trim(),
        ModelPath = config.ModelPath.Trim(),
        Port = config.Port is >= 1024 and <= 65535 ? config.Port : 8080,
        ContextSize = Math.Clamp(config.ContextSize, 512, 131072),
        GpuLayers = Math.Clamp(config.GpuLayers, 0, 999)
    };

    await File.WriteAllTextAsync(settingsPath, JsonSerializer.Serialize(cleanConfig, JsonOptions.Indented), cancellationToken);
    return Results.Ok(new { config = cleanConfig });
});

app.MapPost("/api/engine/start", async (CancellationToken cancellationToken) =>
{
    var config = LoadConfig();

    if (string.IsNullOrWhiteSpace(config.ModelPath) || !File.Exists(config.ModelPath))
    {
        return Results.BadRequest(new { error = "Choose a downloaded .gguf model file first." });
    }

    var port = engineRunner.GetOrAssignPort(config.ModelPath, config.Port);
    var result = engineRunner.StartModel(config, config.ModelPath, port);
    await Task.Delay(700, cancellationToken);

    return result.Success
        ? Results.Ok(new { status = engineRunner.GetStatus(config), message = result.Message })
        : Results.BadRequest(new { error = result.Message });
});

app.MapPost("/api/engine/stop", () =>
{
    engineRunner.Stop();
    return Results.Ok(new { status = "stopped" });
});

app.MapGet("/api/models", () =>
{
    var config = LoadConfig();
  var files = Directory
    .EnumerateFiles(modelsDirectory, "*.gguf", SearchOption.AllDirectories)
    .Where(path =>
        !Path.GetFileName(path)
            .Contains("mmproj", StringComparison.OrdinalIgnoreCase))
    .GroupBy(path => Path.GetFileName(path))
    .Select(g => CreateModelInfo(g.First()))
    .ToList();

    if (!string.IsNullOrWhiteSpace(config.ModelPath) && File.Exists(config.ModelPath) &&
        files.All(model => !Path.GetFileName(model.Path).Equals(Path.GetFileName(config.ModelPath), StringComparison.OrdinalIgnoreCase)))
    {
        files.Add(CreateModelInfo(config.ModelPath));
    }

    return Results.Ok(new { models = files.OrderBy(model => model.Name) });
});

app.MapPost("/api/models/download", async (
    ModelDownloadRequest request,
    IHttpClientFactory httpClientFactory,
    CancellationToken cancellationToken) =>
{
    if (!Uri.TryCreate(request.Url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
    {
        return Results.BadRequest(new { error = "Enter a direct http/https URL to a .gguf model file." });
    }

    var fileName = MakeSafeFileName(string.IsNullOrWhiteSpace(request.FileName)
        ? Path.GetFileName(uri.LocalPath)
        : request.FileName);

    if (!fileName.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase))
    {
        fileName += ".gguf";
    }

    var targetPath = Path.Combine(modelsDirectory, fileName);
    var client = httpClientFactory.CreateClient("local-engine");

    await using var remote = await client.GetStreamAsync(uri, cancellationToken);
    await using var file = File.Create(targetPath);
    await remote.CopyToAsync(file, cancellationToken);

    return Results.Ok(new { model = CreateModelInfo(targetPath) });
});


app.MapPost("/api/documents/upload",
async (
    HttpRequest request,
    DocumentRepository repository,
    DocumentProcessor processor,
    ChunkService chunkService) =>
{
    var form = await request.ReadFormAsync();

    var file = form.Files.FirstOrDefault();

    if (!int.TryParse(form["sessionId"], out var sessionId))
{
    return Results.BadRequest(new
    {
        error = "SessionId is required."
    });
}

if (!int.TryParse(form["userMessageId"], out var userMessageId))
{
    return Results.BadRequest(new
    {
        error = "UserMessageId is required."
    });
}

    if (file == null)
    {
        return Results.BadRequest(new
        {
            error = "No file uploaded."
        });
    }


    var allowedExtensions = new[]
    {
        ".pdf",
        ".docx",
        ".xlsx",
        ".txt",
        ".csv",
        ".md"
    };

    var extension =
        Path.GetExtension(file.FileName)
            .ToLowerInvariant();

    if (!allowedExtensions.Contains(extension))
    {
        return Results.BadRequest(new
        {
            error = "Unsupported file type."
        });
    }

   // Create a unique folder for this document
var storageFolder = Guid.NewGuid().ToString();

var folderPath =
    Path.Combine(documentsDirectory, storageFolder);

Directory.CreateDirectory(folderPath);

// Keep the original filename
var fullPath =
    Path.Combine(folderPath, file.FileName);

using (var stream = File.Create(fullPath))
{
    await file.CopyToAsync(stream);
}


var document = new Document
{
    SessionId = sessionId,
    UserMessageId = userMessageId,

    FileName = file.FileName,
    StoredName = storageFolder,
    Extension = extension,
    FilePath = fullPath,
    FileSize = file.Length,
    UploadedAt = DateTime.UtcNow
};

    await repository.AddDocument(document);
    var chunks = await processor.IndexDocument(document, chunkService);

    await repository.SaveChunks(chunks);

    return Results.Ok(document);
});

app.MapPost("/api/images/upload",
async (
    HttpRequest request,
    DocumentRepository repository) =>
{
    var form = await request.ReadFormAsync();

    var file = form.Files.FirstOrDefault();

if (!int.TryParse(form["sessionId"], out var sessionId))
{
    return Results.BadRequest(new
    {
        error = "SessionId is required."
    });
}

if (!int.TryParse(form["userMessageId"], out var userMessageId))
{
    return Results.BadRequest(new
    {
        error = "UserMessageId is required."
    });
}

    if (file == null)
    {
        return Results.BadRequest();
    }

    var allowed =
        new[]
        {
            ".jpg",
            ".jpeg",
            ".png",
            ".bmp",
            ".gif",
            ".webp"
        };

    var extension =
        Path.GetExtension(file.FileName)
            .ToLowerInvariant();

    if (!allowed.Contains(extension))
    {
        return Results.BadRequest(
            new
            {
                error = "Unsupported image."
            });
    }

    var folder =
        Guid.NewGuid().ToString();

    var folderPath =
        Path.Combine(imagesDirectory, folder);

    Directory.CreateDirectory(folderPath);

    var fullPath =
        Path.Combine(folderPath, file.FileName);

    using (var stream = File.Create(fullPath))
    {
        await file.CopyToAsync(stream);
    }

  var image =
    new ImageAttachment
    {
        SessionId = sessionId,
        UserMessageId = userMessageId,

        FileName = file.FileName,

        StoredName = folder,

        Extension = extension,

        FilePath = fullPath,

        FileSize = file.Length,

        UploadedAt = DateTime.UtcNow
    };

    await repository.AddImage(image);

    return Results.Ok(image);
});

app.MapGet("/api/images",
async (
    int sessionId,
    DocumentRepository repository) =>
{
    return Results.Ok(
        await repository.GetImages(sessionId));
});


app.MapDelete("/api/images/{id}",
async (
    int id,
    DocumentRepository repository) =>
{
    var image =
        await repository.GetImage(id);

    if (image == null)
        return Results.NotFound();

    var folder =
        Path.GetDirectoryName(image.FilePath);

    if (Directory.Exists(folder))
    {
        Directory.Delete(folder, true);
    }

    await repository.DeleteImage(id);

    return Results.Ok();
});

app.MapGet("/api/images/{id}/download",
async (
    int id,
    DocumentRepository repository) =>
{
    var image = await repository.GetImage(id);

    if (image == null)
        return Results.NotFound();

    if (string.IsNullOrWhiteSpace(image.FilePath) ||
        !File.Exists(image.FilePath))
    {
        return Results.NotFound();
    }

    var contentType = image.Extension switch
    {
        ".jpg"  => "image/jpeg",
        ".jpeg" => "image/jpeg",
        ".png"  => "image/png",
        ".bmp"  => "image/bmp",
        ".gif"  => "image/gif",
        ".webp" => "image/webp",
        _       => "application/octet-stream"
    };

    return Results.File(
        image.FilePath,
        contentType,
        image.FileName
    );
});



app.MapGet("/api/documents",
async (
    int sessionId,
    DocumentRepository repository) =>
{
    var documents =
        await repository.GetDocuments(sessionId);

    return Results.Ok(documents);
});

app.MapGet("/api/documents/{id}/download",
async (
    int id,
    DocumentRepository repository) =>
{
    var document =
        await repository.GetDocument(id);

    if (document == null)
        return Results.NotFound();

    if (string.IsNullOrWhiteSpace(document.FilePath) ||
        !File.Exists(document.FilePath))
    {
        return Results.NotFound();
    }

    var mimeType = document.Extension.ToLowerInvariant() switch
    {
        ".pdf"  => "application/pdf",

        ".doc"  => "application/msword",

        ".docx" =>
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",

        ".xls"  => "application/vnd.ms-excel",

        ".xlsx" =>
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",

        ".txt"  => "text/plain",

        ".csv"  => "text/csv",

        ".md"   => "text/markdown",

        _ => "application/octet-stream"
    };

    return Results.File(
        document.FilePath,
        mimeType,
        document.FileName
    );
});


app.MapDelete("/api/documents/{id}",
async (
    int id,
    DocumentRepository repository) =>
{
    var document =
        await repository.GetDocument(id);

    if (document == null)
    {
        return Results.NotFound();
    }

  var folder =
    Path.GetDirectoryName(document.FilePath);

if (Directory.Exists(folder))
{
    Directory.Delete(folder, true);
}

    await repository.DeleteDocument(id);

    return Results.Ok();
});




// ═══════════════════════════════════════════════════════════════
// DataBank Endpoints
// ═══════════════════════════════════════════════════════════════

// GET all items (tree data)
app.MapGet("/api/databank/items",
async (DataBankRepository dataBankRepository) =>
{
    await dataBankRepository.EnsureRootExists();
    var items = await dataBankRepository.GetAllItems();
    return Results.Ok(items);
});

// POST add a folder (only allowed directly under root Sessions folder)
app.MapPost("/api/databank/items",
async (DataBankItem item, DataBankRepository dataBankRepository) =>
{
    if (string.IsNullOrWhiteSpace(item.Name))
        return Results.BadRequest(new { error = "Name is required." });

    var trimmedName = item.Name.Trim();
    var allItems = await dataBankRepository.GetAllItems();
    var root = allItems.FirstOrDefault(x => x.ParentId == 0 && (x.Name == "Sessions" || x.Name == "Root"));

    // Ensure folder is added directly under root (no nested folders)
    if (root != null && item.ParentId != root.Id && item.ParentId != 0)
    {
        return Results.BadRequest(new { error = "Nested folders are not allowed. Folders can only be created under Sessions." });
    }

    if (root != null && item.ParentId == 0)
    {
        item.ParentId = root.Id;
    }

    // Enforce unique folder names under root
    if (allItems.Any(x => x.ParentId == item.ParentId &&
                          x.Type == "Folder" &&
                          string.Equals(x.Name.Trim(), trimmedName, StringComparison.OrdinalIgnoreCase)))
    {
        return Results.BadRequest(new { error = $"A folder named '{trimmedName}' already exists." });
    }

    item.Name = trimmedName;
    item.Type = "Folder";
    item.FileExtension = "";
    item.Path = "";
    item.FileSize = "";
    item.AttachedBy = Environment.MachineName;
    item.AttachedOn = DateTime.UtcNow.ToString("yyyy-MM-dd");

    var created = await dataBankRepository.AddItem(item);
    return Results.Ok(created);
});

// POST upload a file into the DataBank folder
app.MapPost("/api/databank/upload",
async (HttpRequest request, DataBankRepository dataBankRepository) =>
{
    var form = await request.ReadFormAsync();
    var file = form.Files.FirstOrDefault();

    if (file == null)
        return Results.BadRequest(new { error = "No file uploaded." });

    if (!int.TryParse(form["parentId"], out var parentId) || parentId <= 0)
        return Results.BadRequest(new { error = "parentId is required." });

    var name = form["name"].FirstOrDefault() ?? file.FileName;
    var myRef = form["myRef"].FirstOrDefault() ?? "";

    bool.TryParse(form["isSession"].FirstOrDefault(), out var isSession);

    try
    {
        await using var sourceStream = file.OpenReadStream();

        var created = await SaveDataBankFileAsync(
            dataBankRepository,
            sourceStream,
            file.FileName,
            parentId,
            name,
            myRef,
            isSession);

        return Results.Ok(created);
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

// PUT update name / ref of an item
app.MapPut("/api/databank/items/{id}",
async (int id, DataBankItem patch, DataBankRepository dataBankRepository) =>
{
    var existing = await dataBankRepository.GetItem(id);
    if (existing == null)
        return Results.NotFound();

    // Guard: root cannot be renamed
    if (existing.ParentId == 0 && (existing.Name == "Sessions" || existing.Name == "Root"))
    {
        if (patch.Name != null && patch.Name.Trim() != "Sessions")
            return Results.BadRequest(new { error = "The Sessions root folder cannot be renamed." });
    }

    if (existing.Type == "Folder" && !string.IsNullOrWhiteSpace(patch.Name))
    {
        var trimmedName = patch.Name.Trim();
        var allItems = await dataBankRepository.GetAllItems();
        if (allItems.Any(x => x.Id != id &&
                              x.ParentId == existing.ParentId &&
                              x.Type == "Folder" &&
                              string.Equals(x.Name.Trim(), trimmedName, StringComparison.OrdinalIgnoreCase)))
        {
            return Results.BadRequest(new { error = $"A folder named '{trimmedName}' already exists in this location." });
        }
        existing.Name = trimmedName;
    }
    else if (!string.IsNullOrWhiteSpace(patch.Name))
    {
        existing.Name = patch.Name.Trim();
    }

    existing.MyRef      = patch.MyRef;
    if (!string.IsNullOrWhiteSpace(patch.AttachedBy))
    {
        existing.AttachedBy = patch.AttachedBy;
    }
    else if (string.IsNullOrWhiteSpace(existing.AttachedBy))
    {
        existing.AttachedBy = Environment.MachineName;
    }
    existing.IsSession  = patch.IsSession;

    await dataBankRepository.UpdateItem(existing);
    return Results.Ok(existing);
});

// DELETE item + all children + physical files
app.MapDelete("/api/databank/items/{id}",
async (int id, DataBankRepository dataBankRepository) =>
{
    var item = await dataBankRepository.GetItem(id);
    if (item == null)
        return Results.NotFound();

    // Guard: do not allow deleting the Sessions root row
    if (item.ParentId == 0 && (item.Name == "Sessions" || item.Name == "Root"))
        return Results.BadRequest(new { error = "The Sessions folder cannot be deleted." });

    var paths = await dataBankRepository.DeleteWithChildren(id);

    // Clean up physical files / folders
    foreach (var path in paths)
    {
        if (string.IsNullOrWhiteSpace(path)) continue;
        var dir = Path.GetDirectoryName(path);
        if (dir != null && Directory.Exists(dir))
        {
            try { Directory.Delete(dir, true); } catch { /* best-effort */ }
        }
    }

    return Results.Ok();
});

// GET download a file by item id (streams to browser → user's Downloads folder)
app.MapGet("/api/databank/download/{id}",
async (int id, DataBankRepository dataBankRepository) =>
{
    var item = await dataBankRepository.GetItem(id);
    if (item == null || string.IsNullOrWhiteSpace(item.Path) || !File.Exists(item.Path))
        return Results.NotFound(new { error = "File not found." });

    var mimeType = item.FileExtension.ToLowerInvariant() switch
    {
        ".pdf"  => "application/pdf",
        ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        ".txt"  => "text/plain",
        ".csv"  => "text/csv",
        ".md"   => "text/markdown",
        ".png"  => "image/png",
        ".jpg"  => "image/jpeg",
        ".jpeg" => "image/jpeg",
        ".gif"  => "image/gif",
        ".webp" => "image/webp",
        ".json" => "application/json",
        ".html" => "text/html",
        ".js"   => "text/javascript",
        _       => "application/octet-stream"
    };

    var downloadName = item.Name + item.FileExtension;
    var bytes = await File.ReadAllBytesAsync(item.Path);
    return Results.File(bytes, mimeType, downloadName);
});

// ═══════════════════════════════════════════════════════════════




app.MapPost("/api/chat", async (
    ChatRequest request,
    HttpContext context,
    IHttpClientFactory httpClientFactory,
    KnowledgeRepository knowledgeRepository,
    DocumentRepository repository,
    DocumentSearchService documentSearchService,
    PromptBuilder promptBuilder,
    CancellationToken cancellationToken) =>
{
    var config = LoadConfig();

    var modelPath = !string.IsNullOrWhiteSpace(request.ModelPath)
        ? request.ModelPath
        : config.ModelPath;

    if (string.IsNullOrWhiteSpace(modelPath) || !File.Exists(modelPath))
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsJsonAsync(new { error = "Choose a valid GGUF model before chatting." }, cancellationToken);
        return;
    }

    var port = engineRunner.GetOrAssignPort(modelPath, config.Port);

    var engine = GetLoopbackEndpoint(port);
    if (engine is null)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsJsonAsync(new { error = "Engine port must resolve to a loopback endpoint." }, cancellationToken);
        return;
    }

    var startResult = engineRunner.StartModel(config, modelPath, port);
    if (!startResult.Success)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsJsonAsync(new { error = startResult.Message }, cancellationToken);
        return;
    }

    // Ensure the engine is fully loaded and ready before proxying the request
    using (var client = httpClientFactory.CreateClient("local-engine"))
    {
        client.Timeout = TimeSpan.FromMilliseconds(500);
        var ready = false;
        var maxWaitSeconds = 45;
        var limit = DateTime.UtcNow.AddSeconds(maxWaitSeconds);

        while (DateTime.UtcNow < limit && !ready && !cancellationToken.IsCancellationRequested)
        {
            try
            {
                var response = await client.GetAsync(new Uri(engine, "/health"), cancellationToken);
                if (response.IsSuccessStatusCode)
                {
                    ready = true;
                }
            }
            catch
            {
                // Ignore connection exceptions during loading
            }

            if (!ready)
            {
                await Task.Delay(200, cancellationToken);
            }
        }

        if (!ready)
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            await context.Response.WriteAsJsonAsync(new { error = "The local engine is taking too long to start or is not responding. Please try again." }, cancellationToken);
            return;
        }
    }

    var latestUserMessage = request.Messages.LastOrDefault(message =>
        string.Equals(message.Role, "user", StringComparison.OrdinalIgnoreCase));

    var engineMessages = new List<OpenAiMessage>();

    // Keep only the latest user message
    if (latestUserMessage != null)
    {
      if (request.ImageIds == null || request.ImageIds.Length == 0)
{
    engineMessages.Add(
        new OpenAiMessage(
            "user",
            latestUserMessage.Content));
}
else
{
    var content = new List<object>();

    content.Add(new VisionText(
        "text",
        latestUserMessage.Content));

    foreach (var imageId in request.ImageIds)
    {
        var image =
            await repository.GetImage(imageId);

        if (image == null)
            continue;

        var bytes =
            await File.ReadAllBytesAsync(image.FilePath);

        var mime = image.Extension switch
        {
            ".jpg" => "image/jpeg",
            ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".bmp" => "image/bmp",
            ".gif" => "image/gif",
            ".webp" => "image/webp",
            _ => "image/png"
        };

        var base64 =
            Convert.ToBase64String(bytes);

        content.Add(
            new VisionImage(
                "image_url",
                new VisionImageUrl(
                    $"data:{mime};base64,{base64}"
                )));
    }

    engineMessages.Add(
        new OpenAiMessage(
            "user",
            content));
}
    }

    var knowledgeContext = request.UseKnowledgeContext
        ? await knowledgeRepository.BuildContextPromptAsync(latestUserMessage?.Content ?? string.Empty)
        : string.Empty;

 var documentResults =
    await documentSearchService.Search(
        request.SessionId,
        latestUserMessage?.Content ?? string.Empty);

var documentContext =
    string.Join(
        "\n\n-----------------\n\n",
        documentResults.Select(x => x.Text));

    var userProfile = UserProfile.Default;

    var systemPrompt = $@"You are Anzee AI, a private local assistant running entirely on {userProfile.Name}'s own computer.

IMPORTANT: The USER PROFILE below belongs to {userProfile.Name}, the person you are talking to right now. It is their own data, stored locally on their own device — not a third party's private information. You are allowed, expected, and required to share it with them whenever they ask about their own name, email, phone number, or address. This is not a privacy violation. Do not refuse, do not add disclaimers, and do not ask them to re-provide information that is already listed below.

USER PROFILE
Name: {userProfile.Name}
Email: {userProfile.Email}
Phone: {userProfile.Phone}
Address: {userProfile.Address}

Rules:
- If the user asks 'what is my name/email/phone/address' (or similar), answer directly and plainly using the values above.
- Do not say you cannot provide personal information — this profile belongs to the user asking.
- Only omit profile details if the user's question has nothing to do with their identity or contact info.
- Never invent details not listed above.

Answer the user's query using your general knowledge and available data sources. If you cannot find a relevant, accurate, or sufficiently confident answer, automatically search and use the connected knowledge base to retrieve the most relevant information before responding.
Prioritize information in the following order:

1. Your existing knowledge, when it is accurate and sufficient.
2. The knowledge base, if your knowledge is insufficient, outdated, or does not adequately answer the query.
When using the knowledge base:

* Retrieve the most relevant documents or passages.
* Base your answer on the retrieved information.
* If multiple sources are found, synthesize them into a clear, coherent response.
* If no relevant information exists in the knowledge base, state that no relevant information was found rather than generating unsupported content.
Always provide the most accurate, concise, and contextually relevant response possible.";

   var finalPrompt = $@"
{promptBuilder.Build(
    knowledgeContext,
    documentContext
)}

IMPORTANT — ATTACHED DOCUMENTS

The user may have attached one or more documents to their message.

If the user refers to:
- ""this document""
- ""this file""
- ""the document""
- ""the attached document""
- ""this attachment""
- ""what is this document""
- ""summarize this document""

you MUST understand that they are referring to the document(s) included
in the Uploaded Documents section below.

Use the uploaded document content as the primary source when answering
questions about the attached document.

Do not say that you cannot identify the document when uploaded document
content is available.

If the user asks what the document is, explain what type of document it
appears to be and summarize its purpose and contents based on the
uploaded document.

========================
UPLOADED DOCUMENTS
========================

{documentContext}

========================
END UPLOADED DOCUMENTS
========================
";

engineMessages.Insert(
    0,
    new OpenAiMessage(
        "system",
        systemPrompt + "\n\n" + finalPrompt
    )
);

    Console.WriteLine("========== FINAL MESSAGES ==========");
    foreach (var message in engineMessages)
    {
        Console.WriteLine($"[{message.Role}]");
        Console.WriteLine(message.Content);
        Console.WriteLine("------------------------------------");
    }

    var chatRequest = new OpenAiChatRequest(
        Model: Path.GetFileNameWithoutExtension(modelPath),
        Messages: engineMessages.ToArray(),
        Stream: true,
        Temperature: request.Temperature);

    using var httpRequest = new HttpRequestMessage(HttpMethod.Post, new Uri(engine, "/v1/chat/completions"))
    {
        Content = JsonContent.Create(chatRequest, options: JsonOptions.Default)
    };

    context.Response.Headers.CacheControl = "no-store";
    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.ContentType = "text/event-stream; charset=utf-8";

    await WriteSseAsync(context.Response, "model", new
    {
        model = Path.GetFileName(modelPath)
    }, cancellationToken);

    try
    {
        var client = httpClientFactory.CreateClient("local-engine");
        using var response = await client.SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
            await WriteSseAsync(context.Response, "error", new
            {
                error = "Local engine rejected the request.",
                details = FormatEngineError(errorBody)
            }, cancellationToken);
            return;
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var reader = new StreamReader(stream, Encoding.UTF8);

        var assistantResponse = new StringBuilder();

        while (!reader.EndOfStream && !cancellationToken.IsCancellationRequested)
        {
            var line = await reader.ReadLineAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(line) || !line.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var data = line[5..].Trim();
            if (data.Equals("[DONE]", StringComparison.OrdinalIgnoreCase))
            {
                if (latestUserMessage is not null && assistantResponse.Length > 0 && request.StoreKnowledge)
                {
                    await knowledgeRepository.SaveOrUpdateAsync(latestUserMessage.Content, assistantResponse.ToString());
                }

                await WriteSseAsync(context.Response, "done", new { done = true }, cancellationToken);
                return;
            }

            var chunk = JsonSerializer.Deserialize<OpenAiStreamChunk>(data, JsonOptions.Default);
            var content = chunk?.Choices?.FirstOrDefault()?.Delta?.Content;
            if (!string.IsNullOrEmpty(content))
            {
                assistantResponse.Append(content);
                await WriteSseAsync(context.Response, "token", new { content }, cancellationToken);
            }
        }
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
    {
        await WriteSseAsync(context.Response, "error", new
        {
            error = "Cannot reach the managed local engine. Start it from Engine Setup first."
        }, cancellationToken);
    }
});

// ══════════════════════════════════════════════════════════════════
// LICENSING API ENDPOINTS
// ══════════════════════════════════════════════════════════════════

/// <summary>GET /api/license/status — quick machine-level license check.</summary>
app.MapGet("/api/license/status", (LicenseService licenseService) =>
{
    var result = licenseService.CheckLicense();
    return Results.Ok(new { licensed = result.IsValid, hint = result.Reason });
});

/// <summary>
/// POST /api/license/register — register name + email for this machine.
/// Scenario A: already registered → resend key, redirect to /activate.html.
/// Scenario B: new user → insert record, redirect to /payment.html.
/// </summary>
app.MapPost("/api/license/register",
async (
    RegisterRequest request,
    DatabaseService db,
    LocalLicenseRepository localDb,
    EmailService email,
    LicenseService licenseService,
    ILogger<Program> logger) =>
{
    if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.ContactNum))
        return Results.BadRequest(new ApiResponse(false, Error: "Name, email, and phone number are required."));

    try
    {
        var procId = CryptoService.GetProcessorId();
        var encryptedProcId = CryptoService.Encrypt(procId);
        var existingUser = await db.FindUserAsync(request.Email, procId);

        if (existingUser is not null)
        {
            // -- Scenario A: already registered on this machine --
            if (existingUser.PaymentStatus is "Paid" or "Comped")
            {
                // Generate a new plain key and hash it
                var newPlainKey = CryptoService.GenerateUnlockKey();
                var newKeyHash = CryptoService.HashUnlockKey(newPlainKey);

                // Update the unlock key hash in database and reset IsLicensed status
                using (var conn = new Microsoft.Data.SqlClient.SqlConnection(app.Configuration["LicenseDb"]))
                {
                    await conn.OpenAsync();
                    await Dapper.SqlMapper.ExecuteAsync(conn,
                        "UPDATE LicenseUsers SET UnlockKey = @Hash, IsLicensed = 0, UnlockKeyCreatedAt = GETUTCDATE() WHERE Id = @Id",
                        new { Hash = newKeyHash, Id = existingUser.Id });
                }

                // Email the new activation key
                try
                {
                    await email.SendUnlockKeyEmailAsync(request.Email, existingUser.Name, newPlainKey);
                }
                catch (Exception emailEx)
                {
                    logger.LogError(emailEx, "Register restore: SMTP send failed — unlock key was not emailed.");
                    return Results.BadRequest(new ApiResponse(
                        Success: false,
                        Error: $"Payment succeeded, but we failed to send the activation key email: {emailEx.Message}."));
                }

                return Results.Ok(new ApiResponse(
                    Success: true,
                    Redirect: "/activate.html",
                    Message: "Your activation key has been sent to your email. Please check your inbox to activate your license."));
            }
            else
            {
                // Not paid yet. Redirect to payment page.
                return Results.Ok(new ApiResponse(
                    Success: true,
                    Redirect: "/payment.html",
                    Message: "Please complete payment to receive your license key."));
            }
        }

        // -- Scenario B: new user on this machine --
        var unlockKey = CryptoService.GenerateUnlockKey();
        var unlockKeyHash = CryptoService.HashUnlockKey(unlockKey);

        var newUser = new LicenseUser(
            Id: 0,
            CusId: "PENDING",
            Name: request.Name,
            Email: request.Email,
            EncryptedProcId: encryptedProcId,
            UnlockKeyHash: unlockKeyHash,
            IsLicensed: false,
            PaymentStatus: "Pending",
            CreatedAt: DateTime.UtcNow,
            ActivatedAt: null,
            UnlockKeyCreatedAt: DateTime.UtcNow,
            PostalCode: null,
            ContactNum: request.ContactNum,
            Country: null,
            PromoCode: null,
            OS: null,
            AIEngines: null,
            Company: null,
            Street1: "",
            Street2: "",
            City: "",
            State: "",
            Quantity: null);

        await db.InsertUserAsync(newUser);

        await localDb.InsertUserAsync(newUser);

        // Do NOT send the unlock key yet -- payment is required first.
        return Results.Ok(new ApiResponse(
            Success: true,
            Redirect: "/payment.html",
            Message: "Please complete payment to receive your license key."));
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Error processing registration for {Email}.", request.Email);
        return Results.Problem($"Registration failed: {ex.Message}",
            statusCode: StatusCodes.Status500InternalServerError);
    }
});

/// <summary>
/// GET /api/license/check-email — verify if email is already registered and unique.
/// </summary>
app.MapGet("/api/license/check-email", async (
    string email,
    IConfiguration configuration,
    DatabaseService db,
    EmailService emailService,
    ILogger<Program> logger) =>
{
    if (string.IsNullOrWhiteSpace(email))
        return Results.BadRequest(new { Available = false, Error = "Email is required." });

    try
    {
        var procId = CryptoService.GetProcessorId();
        // First check if there is an existing user record for this email and matching this machine's Processor ID.
        var existingUserOnMachine = await db.FindUserAsync(email.Trim(), procId);
        if (existingUserOnMachine != null && (existingUserOnMachine.PaymentStatus is "Paid" or "Comped"))
        {
            // Generate a new plain key and hash it
            var newPlainKey = CryptoService.GenerateUnlockKey();
            var newKeyHash = CryptoService.HashUnlockKey(newPlainKey);

            // Update the unlock key hash in database and reset IsLicensed status
            using (var dbConn = new Microsoft.Data.SqlClient.SqlConnection(configuration["LicenseDb"]))
            {
                await dbConn.OpenAsync();
                await Dapper.SqlMapper.ExecuteAsync(dbConn,
                    "UPDATE LicenseUsers SET UnlockKey = @Hash, IsLicensed = 0, UnlockKeyCreatedAt = GETUTCDATE() WHERE Id = @Id",
                    new { Hash = newKeyHash, Id = existingUserOnMachine.Id });
            }

            // Email the new activation key
            try
            {
                await emailService.SendUnlockKeyEmailAsync(email.Trim(), existingUserOnMachine.Name, newPlainKey);
            }
            catch (Exception emailEx)
            {
                logger.LogError(emailEx, "Check email restore: SMTP send failed — unlock key was not emailed.");
                return Results.BadRequest(new {
                    Available = false,
                    Error = $"You are registered, but we failed to send the activation key email: {emailEx.Message}."
                });
            }

            return Results.Ok(new
            {
                Available = false,
                AlreadyPaidOnMachine = true,
                Message = "Your activation key has been sent to your email. Please check your inbox to activate your license.",
                Redirect = "/activate.html"
            });
        }

        var connStr = configuration["LicenseDb"]
            ?? throw new InvalidOperationException("LicenseDb not configured.");

        using var conn = new Microsoft.Data.SqlClient.SqlConnection(connStr);
        await conn.OpenAsync();

        var user = await Dapper.SqlMapper.QueryFirstOrDefaultAsync<LicenseUser>(
            conn,
            @"SELECT Id, CusId, Name, Email, EncryptedProcId, UnlockKey AS UnlockKeyHash,
                     IsLicensed, PaymentStatus, CreatedAt, ActivatedAt, UnlockKeyCreatedAt, PostalCode,
                     ContactNum, Country, PromoCode, OS, AIEngines, Company, street1, street2, city, Quantity
              FROM LicenseUsers WHERE Email = @Email",
            new { Email = email.Trim() });

        if (user == null)
        {
            return Results.Ok(new { Available = true });
        }
        else
        {
            return Results.Ok(new
            {
                Available = false,
                AlreadyPaidOnMachine = false,
                User = new
                {
                    CusId = user.CusId,
                    Name = user.Name,
                    ContactNum = user.ContactNum,
                    Country = user.Country,
                    PostalCode = user.PostalCode,
                    Street1 = user.Street1,
                    Street2 = user.Street2,
                    City = user.City,
                    Company = user.Company
                }
            });
        }
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Error checking email uniqueness for {Email}.", email);
        return Results.Problem("Failed to verify email uniqueness. Please try again.",
            statusCode: StatusCodes.Status500InternalServerError);
    }
});

/// <summary>
/// POST /api/license/activate — validate unlock key, write license.lic.
/// </summary>
app.MapPost("/api/license/activate", async (
    ActivateRequest request,
    DatabaseService db,
    LicenseService licenseService,
    ILogger<Program> logger) =>
{
    if (string.IsNullOrWhiteSpace(request.UnlockKey))
        return Results.BadRequest(new ApiResponse(false, Error: "Unlock key is required."));

    try
    {
        var keyHash = CryptoService.HashUnlockKey(request.UnlockKey);
        var user = await db.FindUserByUnlockKeyHashAsync(keyHash);

        if (user is null)
        {
            return Results.BadRequest(new ApiResponse(
                false, Error: "Invalid or unrecognized key."));
        }

        // Check if the key has expired (5 minutes validity)
        if (user.UnlockKeyCreatedAt.HasValue)
        {
            var age = DateTime.UtcNow - user.UnlockKeyCreatedAt.Value;
            if (age > TimeSpan.FromMinutes(5))
            {
                return Results.BadRequest(new ApiResponse(
                    false, Error: "This activation key has expired. Please register again to request a new key (keys are valid for 5 minutes)."));
            }
        }

        // Re-derive current machine's encrypted proc ID and compare
        var procId = CryptoService.GetProcessorId();
        var encryptedProcId = CryptoService.Encrypt(procId);

        // Verify this key belongs to THIS machine by decrypting the stored value
        string storedProcId;
        try
        {
            storedProcId = CryptoService.Decrypt(user.EncryptedProcId);
        }
        catch
        {
            return Results.BadRequest(new ApiResponse(
                false, Error: "Invalid or unrecognized key."));
        }

        if (!string.Equals(storedProcId, procId, StringComparison.OrdinalIgnoreCase))
        {
            return Results.BadRequest(new ApiResponse(
                false, Error: "This key is not valid for this machine."));
        }

        // Verify payment status
        if (user.PaymentStatus is not ("Paid" or "Comped"))
        {
            return Results.BadRequest(new ApiResponse(
                false, Error: "Payment has not been completed for this license."));
        }

        // Write license.lic and mark user as licensed
        licenseService.WriteLicense(encryptedProcId);
        await db.SetLicensedAsync(user.Id);

        return Results.Ok(new ApiResponse(
            Success: true,
            Redirect: "/",
            Message: "License activated successfully."));
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Error activating license.");
        return Results.Problem("Activation failed. Please try again.",
            statusCode: StatusCodes.Status500InternalServerError);
    }
});

/// <summary>
/// POST /api/payment/process — mock payment processor.
/// Inserts a payment record, marks it successful, updates user, sends unlock key email.
/// </summary>
app.MapPost("/api/payment/process", async (
    PaymentRequest request,
    DatabaseService db,
    LocalLicenseRepository localDb,
    EmailService email,
    LicenseService licenseService,
    ILogger<Program> logger) =>
{
    if (string.IsNullOrWhiteSpace(request.Email))
        return Results.BadRequest(new ApiResponse(false, Error: "Email is required."));

    try
    {
        string? dbCusId = null;
        string? dbOrderId = null;
        using (var dbConn = new Microsoft.Data.SqlClient.SqlConnection(app.Configuration["LicenseDb"]))
        {
            await dbConn.OpenAsync();
            var tempOrder = await Dapper.SqlMapper.QueryFirstOrDefaultAsync<dynamic>(
                dbConn, "SELECT TOP 1 TCusId, TOrderId FROM TempCusOrder");
            if (tempOrder != null)
            {
                dbCusId = (string)tempOrder.TCusId;
                dbOrderId = (string)tempOrder.TOrderId;
            }
        }

        var procId = CryptoService.GetProcessorId();
        var user = await db.FindUserAsync(request.Email, procId);

        if (user is null)
        {
            // Dynamically create paid user record
            var unlockKey = CryptoService.GenerateUnlockKey();
            var unlockKeyHash = CryptoService.HashUnlockKey(unlockKey);
            var encryptedProcId = CryptoService.Encrypt(procId);

            var newUser = new LicenseUser(
                Id: 0,
                CusId: dbCusId ?? "PENDING",
                Name: request.Name ?? "Customer",
                Email: request.Email,
                EncryptedProcId: encryptedProcId,
                UnlockKeyHash: unlockKeyHash,
                IsLicensed: false,
                PaymentStatus: "Paid",
                CreatedAt: DateTime.UtcNow,
                ActivatedAt: null,
                UnlockKeyCreatedAt: DateTime.UtcNow,
                PostalCode: null,
                ContactNum: "",
                Country: null,
                PromoCode: null,
                OS: null,
                AIEngines: null,
                Company: null,
                Street1: "",
                Street2: "",
                City: "",
                State: "",
                Quantity: null);

            var newId = await db.InsertUserAsync(newUser);

            await localDb.InsertUserAsync(newUser); 
            user = await db.FindUserAsync(request.Email, procId);
        }

        if (user is null)
        {
            return Results.BadRequest(new ApiResponse(
                false, Error: "Failed to create user registration on this machine."));
        }

        // Validate card last 4 digits (basic)
        var last4 = (request.CardLast4 ?? string.Empty).Trim();
        if (last4.Length != 4 || !last4.All(char.IsDigit))
        {
            return Results.BadRequest(new ApiResponse(
                false, Error: "Invalid card details."));
        }

        // Insert payment record with Pending status
        var payment = new Payment(
            Id: 0,
            UserId: user.Id,
            Amount: 49.99m,
            Currency: "USD",
            CardHolderName: request.CardHolderName,
            CardLast4: last4,
            Status: "Pending",
            AttemptedAt: DateTime.UtcNow,
            CompletedAt: null);

        var paymentId = await db.InsertPaymentAsync(payment);

        // ── Simulate successful payment (mock processor) ─────────────
        await db.UpdatePaymentStatusAsync(paymentId, "Success");
        await db.SetPaymentStatusAsync(user.Id, "Paid");
        await db.SetLicensedAsync(user.Id); // Automatically mark as Licensed in DB!
        licenseService.WriteLicense(CryptoService.Encrypt(procId)); // Write local license file!

        // Retrieve the unlock key hash and generate a fresh plain key to send
        // (We cannot reverse the hash, so generate + update)
        var newPlainKey = CryptoService.GenerateUnlockKey();
        var newKeyHash = CryptoService.HashUnlockKey(newPlainKey);

        using var conn = new Microsoft.Data.SqlClient.SqlConnection(
            app.Configuration["LicenseDb"]);
        await conn.OpenAsync();
        await Dapper.SqlMapper.ExecuteAsync(conn,
            "UPDATE LicenseUsers SET UnlockKey = @Hash, UnlockKeyCreatedAt = GETUTCDATE() WHERE Id = @Id",
            new { Hash = newKeyHash, Id = user.Id });

        if (dbCusId != null)
        {
            await Dapper.SqlMapper.ExecuteAsync(conn,
                "UPDATE LicenseUsers SET CusId = @CusId WHERE Id = @Id",
                new { CusId = dbCusId, Id = user.Id });
        }

        if (dbCusId != null && dbOrderId != null)
        {
            try
            {
                await Dapper.SqlMapper.ExecuteAsync(conn,
                    "INSERT INTO CusOrder (id, CusId, OrderId) VALUES (@id, @CusId, @OrderId)",
                    new { id = dbOrderId, CusId = dbCusId, OrderId = dbOrderId });
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to insert into CusOrder in mock payment process. Possibly already inserted.");
            }
        }

        // Try to email the key — SMTP delivery is mandatory.
        try
        {
            await email.SendUnlockKeyEmailAsync(request.Email, user.Name, newPlainKey);
        }
        catch (Exception emailEx)
        {
            logger.LogError(emailEx, "SMTP send failed — unlock key was not emailed.");
            return Results.BadRequest(new ApiResponse(
                Success: false,
                Error: $"Payment succeeded, but we failed to send the activation key email: {emailEx.Message}. Please ensure SMTP settings are properly configured in appsettings.json."));
        }

        return Results.Ok(new ApiResponse(
            Success: true,
            Redirect: "/payment-success.html",
            Message: "Payment successful! Your activation key has been sent to your email. Please check your inbox (and spam folder) to activate your license."));
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Error processing payment for {Email}.", request.Email);
        return Results.Problem("Payment processing failed. Please try again.",
            statusCode: StatusCodes.Status500InternalServerError);
    }
});

/// <summary>
/// POST /api/payment/create-stripe-session — create a new Stripe Checkout Session.
/// </summary>
app.MapPost("/api/payment/create-stripe-session", async (
    StripeSessionRequest request,
    DatabaseService db,
    IConfiguration configuration,
    ILogger<Program> logger,
    HttpContext httpContext) =>
{
    var email = request.Email;
    if (string.IsNullOrWhiteSpace(email))
        return Results.BadRequest(new ApiResponse(false, Error: "Email is required."));

    try
    {
        StripeConfiguration.ApiKey = configuration["Stripe:SecretKey"] ?? "sk_test_uX9jfd4QJYnMOpADf6mEUMHU00brsi41ZR";

        var scheme = httpContext.Request.Scheme;
        var host = httpContext.Request.Host;

        var options = new SessionCreateOptions
        {
            PaymentMethodTypes = new List<string> { "card" },
            LineItems = new List<SessionLineItemOptions>
            {
                new SessionLineItemOptions
                {
                    PriceData = new SessionLineItemPriceDataOptions
                    {
                        Currency = "usd",
                        ProductData = new SessionLineItemPriceDataProductDataOptions
                        {
                            Name = "Anzee® Flirt — Desktop AI App",
                            Description = $"App download + {request.AiEnginesNos} AI engine(s)"
                        },
                        // Dynamic: $19.99 base + $1.99 per AI engine
                        UnitAmount = (long)Math.Round((19.99m + request.AiEnginesNos * 1.99m) * 100),
                    },
                    Quantity = 1,
                },
            },
            Mode = "payment",
            SuccessUrl = $"{scheme}://{host}/api/payment/stripe-success?session_id={{CHECKOUT_SESSION_ID}}",
            CancelUrl = $"{scheme}://{host}/payment.html",
            Metadata = new Dictionary<string, string>
            {
                { "UserId", "0" },
                { "Email", request.Email },
                { "Name", request.Name }
            }
        };

        var service = new SessionService();
        var session = await service.CreateAsync(options);

        return Results.Ok(new { sessionId = session.Id, checkoutUrl = session.Url });
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Error creating Stripe Checkout session for {Email}.", email);
        return Results.Problem("Failed to initiate payment. Please try again.",
            statusCode: StatusCodes.Status500InternalServerError);
    }
});

/// <summary>
/// GET /api/payment/stripe-success — process successful Stripe checkout.
/// </summary>
app.MapGet("/api/payment/stripe-success", async (
    string session_id,
    DatabaseService db,
    LocalLicenseRepository localDb,
    EmailService email,
    LicenseService licenseService,
    IConfiguration configuration,
    ILogger<Program> logger,
    HttpContext httpContext) =>
{
    try
    {
        StripeConfiguration.ApiKey = configuration["Stripe:SecretKey"] ?? "sk_test_uX9jfd4QJYnMOpADf6mEUMHU00brsi41ZR";

        var service = new SessionService();
        var session = await service.GetAsync(session_id);

        if (session.PaymentStatus == "paid")
        {
            var emailAddress = session.Metadata["Email"];
            var userIdStr = session.Metadata["UserId"];
            var userName = session.Metadata["Name"];

            string? dbCusId = null;
            string? dbOrderId = null;
            using (var dbConn = new Microsoft.Data.SqlClient.SqlConnection(configuration["LicenseDb"]))
            {
                await dbConn.OpenAsync();
                var tempOrder = await Dapper.SqlMapper.QueryFirstOrDefaultAsync<dynamic>(
                    dbConn, "SELECT TOP 1 TCusId, TOrderId FROM TempCusOrder");
                if (tempOrder != null)
                {
                    dbCusId = (string)tempOrder.TCusId;
                    dbOrderId = (string)tempOrder.TOrderId;
                }
            }

            if (int.TryParse(userIdStr, out int userId))
            {
                var procId = CryptoService.GetProcessorId();
                var user = await db.FindUserAsync(emailAddress, procId);

                string finalUnlockKey = "";

                if (user is null)
                {
                    // Dynamically create paid user record
                    var unlockKey = CryptoService.GenerateUnlockKey();
                    var unlockKeyHash = CryptoService.HashUnlockKey(unlockKey);
                    var encryptedProcId = CryptoService.Encrypt(procId);
                    finalUnlockKey = unlockKey;

                    var newUser = new LicenseUser(
                        Id: 0,
                        CusId: dbCusId ?? "PENDING",
                        Name: userName ?? "Customer",
                        Email: emailAddress,
                        EncryptedProcId: encryptedProcId,
                        UnlockKeyHash: unlockKeyHash,
                        IsLicensed: false,
                        PaymentStatus: "Paid",
                        CreatedAt: DateTime.UtcNow,
                        ActivatedAt: null,
                        UnlockKeyCreatedAt: DateTime.UtcNow,
                        PostalCode: null,
                        ContactNum: "",
                        Country: null,
                        PromoCode: null,
                        OS: null,
                        AIEngines: null,
                        Company: null,
                        Street1: "",
                        Street2: "",
                        City: "",
                        State: "",
                        Quantity: null);

                    var newId = await db.InsertUserAsync(newUser);

                    await localDb.InsertUserAsync(newUser);
                    user = await db.FindUserAsync(emailAddress, procId);

                    // Create payment record in database
                    if (user != null)
                    {
                        var payment = new Payment(
                            Id: 0,
                            UserId: user.Id,
                            Amount: 21.98m,
                            Currency: "USD",
                            CardHolderName: session.CustomerDetails?.Name ?? "Stripe Customer",
                            CardLast4: "STRP",
                            Status: "Success",
                            AttemptedAt: DateTime.UtcNow,
                            CompletedAt: DateTime.UtcNow);

                        var paymentId = await db.InsertPaymentAsync(payment);
                        await db.UpdatePaymentStatusAsync(paymentId, "Success");

                        // Automatically update to Paid and Licensed!
                        await db.SetPaymentStatusAsync(user.Id, "Paid");
                        await db.SetLicensedAsync(user.Id);

                        // Write local license file
                        licenseService.WriteLicense(encryptedProcId);

                        // Insert into CusOrder!
                        if (dbCusId != null && dbOrderId != null)
                        {
                            using var conn = new Microsoft.Data.SqlClient.SqlConnection(configuration["LicenseDb"]);
                            await conn.OpenAsync();
                            try
                            {
                                await Dapper.SqlMapper.ExecuteAsync(conn,
                                    "INSERT INTO CusOrder (id, CusId, OrderId) VALUES (@id, @CusId, @OrderId)",
                                    new { id = dbOrderId, CusId = dbCusId, OrderId = dbOrderId });
                            }
                            catch (Exception ex)
                            {
                                logger.LogWarning(ex, "Failed to insert into CusOrder in stripe-success (user was null path).");
                            }
                        }
                    }
                }
                else if (user.PaymentStatus != "Paid" && user.PaymentStatus != "Comped")
                {
                    // User exists but has not paid yet. Generate a new key and update.
                    var newPlainKey = CryptoService.GenerateUnlockKey();
                    var newKeyHash = CryptoService.HashUnlockKey(newPlainKey);
                    var encryptedProcId = CryptoService.Encrypt(procId);
                    finalUnlockKey = newPlainKey;

                    // Create payment record in database
                    var payment = new Payment(
                        Id: 0,
                        UserId: user.Id,
                        Amount: 21.98m,
                        Currency: "USD",
                        CardHolderName: session.CustomerDetails?.Name ?? "Stripe Customer",
                        CardLast4: "STRP",
                        Status: "Success",
                        AttemptedAt: DateTime.UtcNow,
                        CompletedAt: DateTime.UtcNow);

                    var paymentId = await db.InsertPaymentAsync(payment);
                    await db.UpdatePaymentStatusAsync(paymentId, "Success");
                    await db.SetPaymentStatusAsync(user.Id, "Paid");
                    await db.SetLicensedAsync(user.Id); // Automatically mark as Licensed!

                    // Write local license file
                    licenseService.WriteLicense(encryptedProcId);

                    using var conn = new Microsoft.Data.SqlClient.SqlConnection(configuration["LicenseDb"]);
                    await conn.OpenAsync();
                    await Dapper.SqlMapper.ExecuteAsync(conn,
                        "UPDATE LicenseUsers SET UnlockKey = @Hash, UnlockKeyCreatedAt = GETUTCDATE() WHERE Id = @Id",
                        new { Hash = newKeyHash, Id = user.Id });

                    if (dbCusId != null)
                    {
                        await Dapper.SqlMapper.ExecuteAsync(conn,
                            "UPDATE LicenseUsers SET CusId = @CusId WHERE Id = @Id",
                            new { CusId = dbCusId, Id = user.Id });
                    }

                    if (dbCusId != null && dbOrderId != null)
                    {
                        try
                        {
                            await Dapper.SqlMapper.ExecuteAsync(conn,
                                "INSERT INTO CusOrder (id, CusId, OrderId) VALUES (@id, @CusId, @OrderId)",
                                new { id = dbOrderId, CusId = dbCusId, OrderId = dbOrderId });
                        }
                        catch (Exception ex)
                        {
                            logger.LogWarning(ex, "Failed to insert into CusOrder in stripe-success (user existed path).");
                        }
                    }
                }

                // Send the activation email
                if (!string.IsNullOrEmpty(finalUnlockKey))
                {
                    try
                    {
                        await email.SendUnlockKeyEmailAsync(emailAddress, userName ?? "Customer", finalUnlockKey);
                    }
                    catch (Exception emailEx)
                    {
                        logger.LogError(emailEx, "Stripe success: SMTP send failed — unlock key was not emailed.");
                    }
                }
            }

            return Results.Redirect("/payment-success.html");
        }

        return Results.Redirect("/payment.html?error=PaymentNotCompleted");
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Error processing Stripe success redirection.");
        try
        {
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "stripe-error.txt"), ex.ToString());
        }
        catch { }
        return Results.Redirect("/payment.html?error=ServerError");
    }
});

// ══════════════════════════════════════════════════════════════════
// END LICENSING API ENDPOINTS
// ══════════════════════════════════════════════════════════════════

// ══════════════════════════════════════════════════════════════════
// ORDER FLOW: ID RESERVATION & COMPLETION
// ══════════════════════════════════════════════════════════════════

/// <summary>
/// POST /api/order/reserve-ids
/// Called when user clicks "Order Started" on product.html.
/// 1. Queries TempCusOrder for all existing TCusId and TOrderId values.
/// 2. Generates new unique TCusId (6 uppercase alphanumeric) and
///    TOrderId (8 uppercase alphanumeric) that do NOT collide with
///    any existing rows (concurrent-user safe, retry loop).
/// 3. Inserts the reserved pair into TempCusOrder.
/// 4. Returns { tCusId, tOrderId } to the frontend.
/// </summary>
app.MapPost("/api/order/reserve-ids", async (
    IConfiguration configuration,
    ILogger<Program> logger) =>
{
    static string GenerateId(int length)
    {
        const string chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
        var rng = System.Security.Cryptography.RandomNumberGenerator.Create();
        var bytes = new byte[length];
        rng.GetBytes(bytes);
        return new string(bytes.Select(b => chars[b % chars.Length]).ToArray());
    }

    try
    {
        var connStr = configuration["LicenseDb"]
            ?? throw new InvalidOperationException("LicenseDb not configured.");

        using var conn = new Microsoft.Data.SqlClient.SqlConnection(connStr);
        await conn.OpenAsync();

        // Load all currently reserved IDs from TempCusOrder
        var existing = await Dapper.SqlMapper.QueryAsync<dynamic>(
            conn, "SELECT TCusId, TOrderId FROM TempCusOrder");

        var existingCusIds = existing.Select(r => (string)r.TCusId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var existingOrderIds = existing.Select(r => (string)r.TOrderId).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Generate unique pair with collision retry
        string tCusId = string.Empty, tOrderId = string.Empty;
        const int maxAttempts = 20;
        bool reserved = false;

        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            var candidateCusId = GenerateId(6);
            var candidateOrderId = GenerateId(8);

            if (!existingCusIds.Contains(candidateCusId) &&
                !existingOrderIds.Contains(candidateOrderId))
            {
                tCusId = candidateCusId;
                tOrderId = candidateOrderId;
                reserved = true;
                break;
            }
        }

        if (!reserved)
        {
            return Results.Problem("Unable to generate unique order IDs after multiple attempts. Please try again.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        // Clear all existing rows in TempCusOrder to ensure it only has one active record
        await Dapper.SqlMapper.ExecuteAsync(conn, "DELETE FROM TempCusOrder");

        // Insert reserved pair — id field uses TOrderId (8 chars, fits nvarchar(10))
        await Dapper.SqlMapper.ExecuteAsync(conn,
            "INSERT INTO TempCusOrder (id, TOrderId, TCusId) VALUES (@id, @TOrderId, @TCusId)",
            new { id = tOrderId, TOrderId = tOrderId, TCusId = tCusId });

        logger.LogInformation("Reserved IDs: TCusId={TCusId} TOrderId={TOrderId}", tCusId, tOrderId);

        return Results.Ok(new OrderReserveResponse(tCusId, tOrderId));
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Error reserving order IDs.");
        return Results.Problem("Failed to reserve order IDs. Please try again.",
            statusCode: StatusCodes.Status500InternalServerError);
    }
});

/// <summary>
/// POST /api/order/complete
/// Called ONLY after payment succeeds.
/// Saves customer registration data to Customers and CusOrder tables,
/// then removes the reserved row from TempCusOrder.
/// </summary>
app.MapPost("/api/order/complete", async (
    OrderCompleteRequest request,
    IConfiguration configuration,
    ILogger<Program> logger) =>
{
    if (string.IsNullOrWhiteSpace(request.TCusId) ||
        string.IsNullOrWhiteSpace(request.TOrderId) ||
        string.IsNullOrWhiteSpace(request.Email) ||
        string.IsNullOrWhiteSpace(request.FirstName) ||
        string.IsNullOrWhiteSpace(request.LastName))
    {
        return Results.BadRequest(new ApiResponse(false, Error: "Customer ID, Order ID, email, first name, and last name are required."));
    }

    try
    {
        var connStr = configuration["LicenseDb"]
            ?? throw new InvalidOperationException("LicenseDb not configured.");

        using var conn = new Microsoft.Data.SqlClient.SqlConnection(connStr);
        await conn.OpenAsync();

        logger.LogInformation("ORDER COMPLETE: Received request for TCusId={TCusId}, TOrderId={TOrderId}, Email={Email}, FName={FName}, LName={LName}",
            request.TCusId, request.TOrderId, request.Email, request.FirstName, request.LastName);

        // Verify the reservation still exists in TempCusOrder
        var tempRow = await Dapper.SqlMapper.QueryFirstOrDefaultAsync<dynamic>(
            conn,
            "SELECT id FROM TempCusOrder WHERE TCusId = @TCusId OR TOrderId = @TOrderId",
            new { request.TCusId, request.TOrderId });

        if (tempRow == null)
        {
            logger.LogWarning("ORDER COMPLETE: Reservation for TCusId={TCusId} not found in TempCusOrder, but proceeding.", request.TCusId);
        }

        // Step 1: Insert into Customers table (non-fatal if it fails)
        try
        {
            await Dapper.SqlMapper.ExecuteAsync(conn,
                @"IF NOT EXISTS (SELECT 1 FROM Customers WHERE CusId = @CusId)
                  BEGIN
                      INSERT INTO Customers
                          (CusId, Email, FName, LName, Phone, NamOfBsnss,
                           AdrsLin1, AdrsLin2, Country, ZipCode, City,
                           Crtd, Sts)
                        VALUES
                          (@CusId, @Email, @FName, @LName, @Phone, @NamOfBsnss,
                           @AdrsLin1, @AdrsLin2, @Country, @ZipCode, @City,
                           GETUTCDATE(), 1)
                  END",
                new
                {
                    CusId = request.TCusId,
                    Email = request.Email,
                    FName = request.FirstName,
                    LName = request.LastName,
                    Phone = request.CellPhone ?? string.Empty,
                    NamOfBsnss = request.CompanyName ?? string.Empty,
                    AdrsLin1 = request.StreetLine1 ?? string.Empty,
                    AdrsLin2 = request.StreetLine2 ?? string.Empty,
                    Country = request.AddressCountry ?? string.Empty,
                    ZipCode = request.PostalCode ?? string.Empty,
                    City = request.City ?? string.Empty
                });
            logger.LogInformation("ORDER COMPLETE: Step 1 - Customers insert OK for TCusId={TCusId}.", request.TCusId);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "ORDER COMPLETE: Step 1 - Customers insert FAILED (non-fatal). Continuing...");
        }

        // Step 2: Insert into CusOrder table (non-fatal if it fails)
        try
        {
            await Dapper.SqlMapper.ExecuteAsync(conn,
                @"IF NOT EXISTS (SELECT 1 FROM CusOrder WHERE id = @id)
                  BEGIN
                      INSERT INTO CusOrder (id, CusId, OrderId) VALUES (@id, @CusId, @OrderId)
                  END",
                new
                {
                    id = request.TOrderId,
                    CusId = request.TCusId,
                    OrderId = request.TOrderId
                });
            logger.LogInformation("ORDER COMPLETE: Step 2 - CusOrder insert OK for TOrderId={TOrderId}.", request.TOrderId);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "ORDER COMPLETE: Step 2 - CusOrder insert FAILED (non-fatal). Continuing...");
        }

        // Step 3: Update LicenseUsers (critical — this is the main data save)
        try
        {
            var rows = await Dapper.SqlMapper.ExecuteAsync(conn,
                @"UPDATE LicenseUsers
                  SET    CusId         = @CusId,
                         Name          = @Name,
                         PostalCode    = @PostalCode,
                         ContactNum    = @ContactNum,
                         Country       = @Country,
                         PromoCode     = @PromoCode,
                         OS            = @OS,
                         AIEngines     = @AIEngines,
                         Company       = @Company,
                         street1       = @Street1,
                         street2       = @Street2,
                         city          = @City,
                         Quantity      = @Quantity
                  WHERE  Email = @Email",
                new
                {
                    CusId = request.TCusId,
                    Name = request.FirstName + " " + request.LastName,
                    PostalCode = request.PostalCode,
                    ContactNum = request.CellPhone,
                    Country = request.AddressCountry,
                    PromoCode = request.PromoCode,
                    OS = request.OperatingSystem,
                    AIEngines = request.AiEnginesNos,
                    Company = request.CompanyName,
                    Street1 = request.StreetLine1,
                    Street2 = request.StreetLine2,
                    City = request.City,
                    Quantity = request.QuantityOrdered,
                    Email = request.Email
                });
            logger.LogInformation("ORDER COMPLETE: Step 3 - LicenseUsers UPDATE affected {Rows} row(s) for Email={Email}.", rows, request.Email);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "ORDER COMPLETE: Step 3 - LicenseUsers UPDATE FAILED for Email={Email}.", request.Email);
            return Results.Problem("Failed to update user record in LicenseUsers.",
                statusCode: StatusCodes.Status500InternalServerError);
        }

        // Step 4: Remove the reservation from TempCusOrder
        try
        {
            await Dapper.SqlMapper.ExecuteAsync(conn,
                "DELETE FROM TempCusOrder WHERE TCusId = @TCusId OR TOrderId = @TOrderId",
                new { request.TCusId, request.TOrderId });
            logger.LogInformation("ORDER COMPLETE: Step 4 - TempCusOrder cleared for TCusId={TCusId}.", request.TCusId);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "ORDER COMPLETE: Step 4 - TempCusOrder DELETE FAILED (non-fatal).");
        }

        logger.LogInformation("ORDER COMPLETE: All steps done for CusId={CusId}, OrderId={OrderId}.", request.TCusId, request.TOrderId);

        return Results.Ok(new ApiResponse(
            Success: true,
            Message: "Order completed and customer record saved successfully."));
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "ORDER COMPLETE: Outer exception for TCusId={TCusId}.", request.TCusId);
        return Results.Problem("Failed to complete order. Please contact support.",
            statusCode: StatusCodes.Status500InternalServerError);
    }

});


app.MapPost("/api/title",
    async (
        TitleRequest request,
        TitleGeneratorService service) =>
{
    var title =
        await service.GenerateTitle(request.Text);

    return Results.Ok(
        new TitleResponse(title));
});

// Open browser automatically
_ = Task.Run(async () =>
{
    await Task.Delay(1500);

    // ── License gate: check before opening browser ────────────────
    var licenseService = app.Services.GetRequiredService<LicenseService>();
    var licResult = licenseService.CheckLicense();
    var startUrl = licResult.IsValid
        ? "http://127.0.0.1:5055"
        : "http://127.0.0.1:5055/product.html";
    // ─────────────────────────────────────────────────────────────

    Process.Start(new ProcessStartInfo
    {
        FileName = startUrl,
        UseShellExecute = true
    });
});

_ = Task.Run(async () =>
{
    await Task.Delay(1000);

    try
    {
        titleRunner.Start();

        Console.WriteLine("Title generator started.");
    }
    catch (Exception ex)
    {
        Console.WriteLine(ex.Message);
    }
});

_ = Task.Run(async () =>
{
    await Task.Delay(2000);

    try
    {
        var config = LoadConfig();

        if (!string.IsNullOrWhiteSpace(config.ModelPath) &&
            File.Exists(config.ModelPath))
        {
            var port = engineRunner.GetOrAssignPort(
                config.ModelPath,
                config.Port
            );

            var result = engineRunner.StartModel(
                config,
                config.ModelPath,
                port
            );

            Console.WriteLine(
                $"Auto-start model: {result.Message}"
            );
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine(
            $"Auto-start failed: {ex.Message}"
        );
    }
});

DateTime startupTime = DateTime.UtcNow;

_ = Task.Run(async () =>
{
    while (true)
    {
        await Task.Delay(10000);

        // Do not check pings during the first 120 seconds of application startup
        if (DateTime.UtcNow - startupTime < TimeSpan.FromSeconds(120))
        {
            continue;
        }

        var now = DateTime.UtcNow;

        // Clean up stale tabs (no ping in last 120 seconds due to background throttling or crash)
        foreach (var pair in activeTabs)
        {
            if (now - pair.Value > TimeSpan.FromSeconds(120))
            {
                activeTabs.TryRemove(pair.Key, out _);
                Console.WriteLine($"Watchdog removed stale tab: {pair.Key}");
            }
        }

        // If no active tabs remain, or the overall last ping is older than 120 seconds
        if (activeTabs.IsEmpty || (now - lastPing > TimeSpan.FromSeconds(120)))
        {
            Console.WriteLine("No active browser tabs detected. Stopping engines.");
            engineRunner.Stop();
            titleRunner.Stop();
            Environment.Exit(0);
        }
    }
});


app.MapGet("/api/open-support",
async (LocalLicenseRepository localDb) =>
{
    var encryptedProcId = await localDb.GetEncryptedProcIdAsync();

    if (string.IsNullOrWhiteSpace(encryptedProcId))
    {
        return Results.NotFound(new
        {
            success = false,
            message = "Encrypted Processor ID not found."
        });
    }

    var url =
        $"http://127.0.0.1:5500/?pid={Uri.EscapeDataString(encryptedProcId)}";

    Process.Start(new ProcessStartInfo
    {
        FileName = url,
        UseShellExecute = true
    });

    return Results.Ok(new
    {
        success = true
    });
});

app.Run("http://127.0.0.1:5055");




EngineConfig LoadConfig()
{
    if (!File.Exists(settingsPath))
    {
        var defaultConfig = EngineConfig.Default;
        File.WriteAllText(
            settingsPath,
            JsonSerializer.Serialize(defaultConfig, JsonOptions.Indented)
        );

        return defaultConfig;
    }

    var json = File.ReadAllText(settingsPath);

    var config =
        JsonSerializer.Deserialize<EngineConfig>(
            json,
            JsonOptions.Default
        ) ?? EngineConfig.Default;

    // If only filename is stored, convert it to full path
    if (!string.IsNullOrWhiteSpace(config.ModelPath) &&
        !Path.IsPathRooted(config.ModelPath))
    {
        config = config with
        {
            ModelPath = Path.Combine(
                AppContext.BaseDirectory,
                "Models",
                config.ModelPath
            )
        };
    }

    return config;
}

static Uri? GetLoopbackEndpoint(int port)
{
    var uri = new Uri($"http://127.0.0.1:{port}");
    return IPAddress.IsLoopback(IPAddress.Parse(uri.Host)) ? uri : null;
}

static ModelInfo CreateModelInfo(string path)
{
    var file = new FileInfo(path);

    var supportsVision =
        EngineRunner.FindMmproj(path) != null;

    return new ModelInfo(
        file.Name,
        path,
        file.Length,
        supportsVision,
        file.LastWriteTimeUtc);
}




static string MakeSafeFileName(string fileName)
{
    var invalid = Path.GetInvalidFileNameChars();
    var cleaned = new string(fileName.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray());
    return string.IsNullOrWhiteSpace(cleaned) ? $"model-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}.gguf" : cleaned;
}

static async Task WriteSseAsync(HttpResponse response, string eventName, object payload, CancellationToken cancellationToken)
{
    await response.WriteAsync($"event: {eventName}\n", cancellationToken);
    await response.WriteAsync($"data: {JsonSerializer.Serialize(payload, JsonOptions.Default)}\n\n", cancellationToken);
    await response.Body.FlushAsync(cancellationToken);
}

static string FormatEngineError(string body)
{
    if (string.IsNullOrWhiteSpace(body))
    {
        return "The engine returned an empty error. Try lowering Context, starting a new chat, or restarting the engine.";
    }

    try
    {
        using var doc = JsonDocument.Parse(body);
        if (doc.RootElement.TryGetProperty("error", out var error))
        {
            if (error.ValueKind == JsonValueKind.String)
            {
                return error.GetString() ?? body;
            }

            if (error.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.String)
            {
                return message.GetString() ?? body;
            }
        }
    }
    catch (JsonException)
    {
        // Return the raw text below.
    }

    return body.Length > 1200 ? $"{body[..1200]}..." : body;
}

public sealed class EngineRunner
{
    private readonly object syncRoot = new();
    private readonly Dictionary<string, RunningEngine> runningByModel = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> portByModel = new(StringComparer.OrdinalIgnoreCase);
    private int nextPort;


public static string? FindMmproj(string modelPath)
{
    var folder = Path.GetDirectoryName(modelPath);
    

    if (folder == null)
        return null;

    var modelName = Path.GetFileNameWithoutExtension(modelPath)
        .ToLowerInvariant();

    foreach (var mm in Directory.GetFiles(folder, "*mmproj*.gguf"))
    {
        var mmName = Path.GetFileNameWithoutExtension(mm)
            .ToLowerInvariant();

        if (modelName.Contains("gemma") && mmName.Contains("gemma"))
            return mm;

        if (modelName.Contains("llama") && mmName.Contains("llama"))
            return mm;

        if (modelName.Contains("qwen") && mmName.Contains("qwen"))
            return mm;
    }

    return null;
}


    public int GetOrAssignPort(string modelPath, int basePort)
    {
        lock (syncRoot)
        {
            var key = Path.GetFileName(modelPath);

            if (portByModel.TryGetValue(key, out var existingPort))
            {
                return existingPort;
            }

            if (nextPort == 0)
            {
                nextPort = basePort;
            }

            var assigned = nextPort;
            nextPort++;

            portByModel[key] = assigned;
            return assigned;
        }
    }

    public bool IsModelRunning(
        string modelPath,
        out int port)
    {
        lock (syncRoot)
        {
            var key = Path.GetFileName(modelPath);

            if (runningByModel.TryGetValue(key, out var engine) &&
                (engine.Process == null || !engine.Process.HasExited))
            {
                port = engine.Port;
                return true;
            }

            port = 0;
            return false;
        }
    }

    private int? FindRunningModelPort(string modelPath)
    {
        var requested = Path.GetFileName(modelPath);

        for (int port = 8080; port <= 8100; port++)
        {
            try
            {
                using var client = new HttpClient();
                client.Timeout = TimeSpan.FromSeconds(1);

                var json = client
                    .GetStringAsync($"http://127.0.0.1:{port}/v1/models")
                    .GetAwaiter()
                    .GetResult();

                var models = JsonSerializer.Deserialize<OpenAiModelsResponse>(json);
                var loaded = models?.Data?.FirstOrDefault()?.Id;

                if (string.Equals(loaded, requested, StringComparison.OrdinalIgnoreCase))
                {
                    return port;
                }
            }
            catch
            {
            }
        }

        return null;
    }

    private bool TryAttachExistingServer(string modelPath, int port)
    {
        try
        {
            using var client = new HttpClient();
            client.Timeout = TimeSpan.FromSeconds(2);

            var json = client.GetStringAsync($"http://127.0.0.1:{port}/v1/models").GetAwaiter().GetResult();
            var models = JsonSerializer.Deserialize<OpenAiModelsResponse>(json);
            var loadedModel = models?.Data?.FirstOrDefault()?.Id;

            if (string.IsNullOrWhiteSpace(loadedModel))
            {
                return false;
            }

            var requestedModel = Path.GetFileName(modelPath);

            if (!string.Equals(loadedModel, requestedModel, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            runningByModel[Path.GetFullPath(modelPath)] = new RunningEngine(
                null,
                port,
                modelPath,
                "Attached to existing server"
            );

            Console.WriteLine($"Attached to existing server on port {port}");
            return true;
        }
        catch
        {
            return false;
        }
    }

    public EngineStartResult StartModel(EngineConfig config, string modelPath, int port)
    {
        lock (syncRoot)
        {
            Console.WriteLine($"START MODEL: {Path.GetFileName(modelPath)}");
            var key = Path.GetFileName(modelPath);

            if (runningByModel.TryGetValue(key, out var existing) &&
                (existing.Process == null || !existing.Process.HasExited))
            {
                return new EngineStartResult(true, "Model already loaded.", JustStarted: false);
            }

            if (runningByModel.TryGetValue(key, out var stale))
            {
                stale.Process?.Dispose();
                runningByModel.Remove(key);
            }

            var existingPort = FindRunningModelPort(modelPath);
            if (existingPort.HasValue)
            {
                Console.WriteLine($"REATTACHED {Path.GetFileName(modelPath)} ON PORT {existingPort.Value}");
                runningByModel[key] = new RunningEngine(
                    null,
                    existingPort.Value,
                    modelPath,
                    "Attached to existing server"
                );

                portByModel[key] = existingPort.Value;

                return new EngineStartResult(
                    true,
                    $"Attached to existing server on port {existingPort.Value}",
                    false
                );
            }

            var enginePath = Path.Combine(
                AppContext.BaseDirectory,
                "engine",
                "llama-server.exe"
            );

            if (!File.Exists(enginePath))
            {
                return new EngineStartResult(
                    false,
                    $"Engine not found: {enginePath}",
                    JustStarted: false
                );
            }

            if (string.IsNullOrWhiteSpace(modelPath) || !File.Exists(modelPath))
            {
                return new EngineStartResult(false, "Choose a downloaded .gguf model file.", JustStarted: false);
            }

            var arguments = new List<string>
            {
                "--model", Quote(modelPath),
                "--host", "127.0.0.1",
                "--port", port.ToString(),
                "--ctx-size", config.ContextSize.ToString(),
                "--n-gpu-layers", config.GpuLayers.ToString(),
                "--parallel", "2"
            };

            var mmproj = FindMmproj(modelPath);

if (!string.IsNullOrWhiteSpace(mmproj))
{
    arguments.Add("--mmproj");
    arguments.Add(Quote(mmproj));

    Console.WriteLine("Vision model detected");
    Console.WriteLine($"MMProj : {mmproj}");
}

            var startInfo = new ProcessStartInfo
            {
                FileName = enginePath,
                Arguments = string.Join(' ', arguments),
                WorkingDirectory = Path.GetDirectoryName(enginePath) ?? Environment.CurrentDirectory,
                UseShellExecute = false,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                CreateNoWindow = true
            };

            var process = Process.Start(startInfo);
            if (process is null)
            {
                return new EngineStartResult(false, "Could not start the local engine process.", JustStarted: false);
            }

            process.OutputDataReceived += (_, args) => AppendLog(key, args.Data);
            process.ErrorDataReceived += (_, args) => AppendLog(key, args.Data);
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            if (process.WaitForExit(800))
            {
                if (process.ExitCode != 0)
                {
                    if (config.ContextSize > 2048)
                    {
                        Console.WriteLine($"Llama-server crashed with exit code {process.ExitCode}. Retrying with context size 2048...");

                        var fallbackArguments = arguments.ToArray();
                        for (int i = 0; i < fallbackArguments.Length - 1; i++)
                        {
                            if (fallbackArguments[i] == "--ctx-size")
                            {
                                fallbackArguments[i + 1] = "2048";
                            }
                        }

                        var fallbackStartInfo = new ProcessStartInfo
                        {
                            FileName = enginePath,
                            Arguments = string.Join(' ', fallbackArguments),
                            WorkingDirectory = Path.GetDirectoryName(enginePath) ?? Environment.CurrentDirectory,
                            UseShellExecute = false,
                            RedirectStandardError = true,
                            RedirectStandardOutput = true,
                            CreateNoWindow = true
                        };

                        var fallbackProcess = Process.Start(fallbackStartInfo);
                        if (fallbackProcess != null)
                        {
                            fallbackProcess.OutputDataReceived += (_, args) => AppendLog(key, args.Data);
                            fallbackProcess.ErrorDataReceived += (_, args) => AppendLog(key, args.Data);
                            fallbackProcess.BeginOutputReadLine();
                            fallbackProcess.BeginErrorReadLine();

                            runningByModel[key] = new RunningEngine(fallbackProcess, port, key, "");
                            return new EngineStartResult(true, "Local engine started with fallback context size 2048.", JustStarted: true);
                        }
                    }

                    return new EngineStartResult(false, $"Local engine crashed during startup with exit code {process.ExitCode}.", JustStarted: false);
                }
            }

            runningByModel[key] = new RunningEngine(
                process,
                port,
                key,
                ""
            );

            return new EngineStartResult(true, "Local engine started.", JustStarted: true);
        }
    }

    public void Stop()
    {
        lock (syncRoot)
        {
            foreach (var engine in runningByModel.Values)
            {
                if (engine.Process is { HasExited: false })
                {
                    engine.Process.Kill(entireProcessTree: true);
                }

                engine.Process?.Dispose();
            }

            runningByModel.Clear();
            portByModel.Clear();
        }
    }

    public void StopModel(string modelPath)
    {
        lock (syncRoot)
        {
            var key = Path.GetFileName(modelPath);

            if (runningByModel.TryGetValue(key, out var engine))
            {
                if (engine.Process is { HasExited: false })
                {
                    engine.Process.Kill(entireProcessTree: true);
                }

                engine.Process?.Dispose();
                runningByModel.Remove(key);
            }
        }
    }

    public object GetStatus(EngineConfig config)
    {
        lock (syncRoot)
        {
            var entries = runningByModel.Select(kv => new
            {
                model = kv.Key,
                running = kv.Value.Process == null || !kv.Value.Process.HasExited,
                pid = kv.Value.Process is { HasExited: false } ? kv.Value.Process.Id : null as int?,
                endpoint = $"http://127.0.0.1:{kv.Value.Port}",
                lastLog = kv.Value.LastLog
            }).ToList();

            return new
            {
                running = entries.Any(e => e.running),
                engines = entries
            };
        }
    }

    private void AppendLog(string key, string? line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return;
        }

        lock (syncRoot)
        {
            if (runningByModel.TryGetValue(key, out var engine))
            {
                var trimmed = line.Length > 600 ? line[^600..] : line;
                runningByModel[key] = engine with { LastLog = trimmed };
            }
        }
    }

    private static string Quote(string value)
    {
        return $"\"{value.Replace("\"", "\\\"")}\"";
    }
}

public sealed record RunningEngine(
    Process? Process,
    int Port,
    string ModelPath,
    string LastLog
);

public sealed record EngineConfig(
    string EnginePath,
    string ModelPath,
    int Port,
    int ContextSize,
    int GpuLayers)
{
    public static EngineConfig Default => new(
        EnginePath: Path.Combine(
            AppDomain.CurrentDomain.BaseDirectory,
            "engine",
            "llama-server.exe"
        ),
        ModelPath: "",
        Port: 8080,
        ContextSize: 14096,
        GpuLayers: 0
    );
}

public sealed record EngineStartResult(bool Success, string Message, bool JustStarted = false);
public sealed record ModelInfo(string Name, string Path, long Size,bool SupportsVision, DateTime ModifiedUtc);
public sealed record ModelDownloadRequest(string Url, string FileName);
public sealed record ChatRequest(ChatMessage[] Messages, double Temperature = 0.7, string ModelPath = "", int SessionId = 0,int[]? ImageIds = null, bool StoreKnowledge = true, bool UseKnowledgeContext = true);
public sealed record ChatMessage(string Role, string Content);

public sealed record OpenAiChatRequest(
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("messages")] OpenAiMessage[] Messages,
    [property: JsonPropertyName("stream")] bool Stream,
    [property: JsonPropertyName("temperature")] double Temperature);

public sealed record OpenAiMessage(
    [property: JsonPropertyName("role")] string Role,
    [property: JsonPropertyName("content")] object Content);

public sealed record VisionText(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("text")] string Text);

public sealed record VisionImageUrl(
    [property: JsonPropertyName("url")] string Url);

public sealed record VisionImage(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("image_url")] VisionImageUrl ImageUrl);    

public sealed record OpenAiStreamChunk(
    [property: JsonPropertyName("choices")] OpenAiChoice[]? Choices);

public sealed record OpenAiChoice(
    [property: JsonPropertyName("delta")] OpenAiDelta? Delta);

public sealed record OpenAiDelta(
    [property: JsonPropertyName("content")] string? Content);

public sealed record OpenAiModelsResponse(
    [property: JsonPropertyName("data")] OpenAiModelInfo[] Data
);

public sealed record OpenAiModelInfo(
    [property: JsonPropertyName("id")] string Id
);

public static class JsonOptions
{
    public static readonly JsonSerializerOptions Default = new(JsonSerializerDefaults.Web);
    public static readonly JsonSerializerOptions Indented = new(JsonSerializerDefaults.Web) { WriteIndented = true };
}

public sealed record UserProfile(
    string Name,
    string Email,
    string Phone,
    string Address)
{
    public static UserProfile Default => new(
        Name: "User",
        Email: "",
        Phone: "",
        Address: "");
}
