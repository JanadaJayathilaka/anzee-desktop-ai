using Dapper;
using LocalPrivateAIChat.Database;
using LocalPrivateAIChat.Entities;
using LocalPrivateAIChat.Models;
using LocalPrivateAIChat.Services;
using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using File = System.IO.File;

AppDomain.CurrentDomain.UnhandledException += (sender, e) =>
{
    try
    {
        var logPath = Path.Combine(AppContext.BaseDirectory, "startup_error.log");
        File.AppendAllText(logPath, $"[{DateTime.Now}] UNHANDLED EXCEPTION: {e.ExceptionObject}\n\n");
    }
    catch { }
};


// -- Check if another instance is already running on port 5055 --
try
{
    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(1));
    using var client = new HttpClient();
    var response = await client.GetAsync("http://127.0.0.1:5055/api/health", cts.Token);
    if (response.IsSuccessStatusCode)
    {
        // Already running. Resolve startup URL based on license validity.
        var licenseService = new LicenseService(Microsoft.Extensions.Logging.Abstractions.NullLogger<LicenseService>.Instance);
        var licResult = licenseService.CheckLicense();
        bool isLicensed = licResult.IsValid;

        var startUrl = isLicensed
            ? "http://127.0.0.1:5055"
            : "http://127.0.0.1:5055/product.html";

        LaunchDesktopApp(startUrl);

        Environment.Exit(0);
    }
}
catch
{
    // Port is free or not our application, proceed with normal startup
}

var startupWorkingDirectory = Directory.GetCurrentDirectory();
Environment.CurrentDirectory = AppContext.BaseDirectory;
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory,
    WebRootPath = Path.Combine(AppContext.BaseDirectory, "wwwroot")
});

// Load appsettings.json from embedded assembly resource (built inside EXE/DLL)
var execAssembly = typeof(Program).Assembly;
var appSettingsResource = execAssembly.GetManifestResourceNames()
    .FirstOrDefault(r => r.EndsWith("appsettings.json", StringComparison.OrdinalIgnoreCase));

if (appSettingsResource != null)
{
    using var resourceStream = execAssembly.GetManifestResourceStream(appSettingsResource);
    if (resourceStream != null)
    {
        builder.Configuration.AddJsonStream(resourceStream);
    }
}

SQLitePCL.Batteries_V2.Init();

builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Logging.AddDebug();

builder.Services.AddHttpClient();
builder.Services.AddControllers();
builder.Services.AddHttpClient("local-engine", client =>
{
    client.Timeout = TimeSpan.FromMinutes(30);
});
builder.Services.AddHttpClient("model-downloader", client =>
{
    client.Timeout = Timeout.InfiniteTimeSpan;
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
{
    AllowAutoRedirect = true,
    MaxAutomaticRedirections = 10,
    AutomaticDecompression = DecompressionMethods.None
});
builder.Services.AddHttpClient("network-probe", client =>
{
    client.Timeout = TimeSpan.FromMilliseconds(2500);
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
{
    AllowAutoRedirect = false
});

// ── Licensing services ───────────────────────────────────────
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
builder.Services.AddSingleton<HardwareAdvisorService>();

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

var contentRoot = AppContext.BaseDirectory;
var modelsDirectory = ResolveModelsDirectory(contentRoot, startupWorkingDirectory);
var activeModelDownloads = new System.Collections.Concurrent.ConcurrentDictionary<string, ModelDownloadProgress>(StringComparer.OrdinalIgnoreCase);
var activeModelDownloadCts = new System.Collections.Concurrent.ConcurrentDictionary<string, CancellationTokenSource>(StringComparer.OrdinalIgnoreCase);
var settingsPath = Path.Combine(contentRoot, "engine-settings.json");
Directory.CreateDirectory(modelsDirectory);

var documentsDirectory = Path.Combine(contentRoot, "Documents");
Directory.CreateDirectory(documentsDirectory);

var imagesDirectory = Path.Combine(contentRoot, "Images");

Directory.CreateDirectory(imagesDirectory);


var dataBankDirectory = Path.Combine(contentRoot, "DataBank");
Directory.CreateDirectory(dataBankDirectory);

var sessionsDirectory = Path.Combine(dataBankDirectory, "Sessions");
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
DateTime lastActivity = DateTime.UtcNow;
var activeTabs = new System.Collections.Concurrent.ConcurrentDictionary<string, DateTime>();
DateTime? paymentCheckoutInitiatedAt = null;

bool isDevelopment = app.Environment.IsDevelopment() || Debugger.IsAttached;
bool enableIdleShutdown = app.Configuration.GetValue<bool>("EnableIdleShutdown", false);
int idleTimeoutMinutes = app.Configuration.GetValue<int>("IdleTimeoutMinutes", 15);
var idleTimeout = TimeSpan.FromMinutes(Math.Max(5, idleTimeoutMinutes));
var staleTabTimeout = TimeSpan.FromMinutes(5);

if (isDevelopment || !enableIdleShutdown)
{
    enableIdleShutdown = false;
    Console.WriteLine("Idle shutdown watchdog is DISABLED. Application and AI engines will run continuously.");
}
else
{
    Console.WriteLine($"Idle shutdown watchdog ENABLED (Timeout: {idleTimeout.TotalMinutes} min, Stale Tab Timeout: {staleTabTimeout.TotalMinutes} min).");
}

void ShutdownAllChildProcesses()
{
    foreach (var kv in activeModelDownloadCts)
    {
        if (activeModelDownloadCts.TryRemove(kv.Key, out var cts))
        {
            try { cts.Cancel(); } catch { }
            try { cts.Dispose(); } catch { }
        }
    }

    try { engineRunner.Stop(); } catch { }
    try { titleRunner.Stop(); } catch { }
}

app.Lifetime.ApplicationStopping.Register(ShutdownAllChildProcesses);
AppDomain.CurrentDomain.ProcessExit += (_, _) => ShutdownAllChildProcesses();
Console.CancelKeyPress += (_, _) => ShutdownAllChildProcesses();

app.Use(async (context, next) =>
{
    lastActivity = DateTime.UtcNow;
    var path = context.Request.Path.Value ?? "/";
    var lowerPath = path.ToLowerInvariant();

    var licenseService = context.RequestServices.GetRequiredService<LicenseService>();

    if (lowerPath == "/activate.html" || lowerPath == "/activate.js")
    {
        if (licenseService.CheckLicense().IsValid)
        {
            context.Response.Redirect("/");
        }
        else
        {
            context.Response.Redirect("/product.html");
        }
        return;
    }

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
        lowerPath == "/otp-modal.css" ||
        lowerPath == "/otp-modal.js" ||
        lowerPath == "/window-size-limit.js" ||
        lowerPath == "/favicon.ico" ||
        lowerPath.StartsWith("/images/") ||
        lowerPath == "/api/health" ||
        lowerPath == "/api/ping" ||
        lowerPath == "/api/client-disconnected" ||
        lowerPath == "/api/app/shutdown" ||
        lowerPath == "/api/license/resend-key" ||
        lowerPath == "/api/license/status" ||
        lowerPath == "/api/license/register" ||
        lowerPath == "/api/license/check-email" ||
        lowerPath == "/api/license/send-otp" ||
        lowerPath == "/api/license/verify-otp" ||
        lowerPath == "/api/license/activate" ||
        lowerPath == "/api/payment/process" ||
        lowerPath == "/api/license/register" ||
        lowerPath == "/api/payment/create-stripe-session" ||
        lowerPath == "/api/payment/create-payment-intent" ||
        lowerPath == "/api/payment/stripe-success" ||
        lowerPath == "/api/license/us-states-tax" ||
        lowerPath == "/api/license/item" ||
        lowerPath == "/invoice.html" ||
        lowerPath == "/api/order/reserve-ids" ||

        lowerPath == "/api/order/complete";

    if (isAllowed)
    {
        await next();
        return;
    }

    // 2. Perform the license check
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

    if (document == null)
        return Results.NotFound();

    var text =
        await processor.Extract(document);

    var chunks =
        chunkService.Split(document.Id, text);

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

        Description = string.IsNullOrWhiteSpace(request.Description)
         ? ""
         : request.Description.Trim(),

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
    UpdateChatSessionRequest request,
    ChatRepository repository) =>
{
    await repository.UpdateSession(id, request.Title, request.Description);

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

app.MapPost("/api/chat/session/{id}/export",
async (
    int id,
    ExportSessionRequest? req,
    ChatRepository repository,
    DataBankRepository dataBankRepository) =>
{
    return await ExportSessionInternal(id, req?.TargetFolderId, req?.Title, req?.Description, req?.UserName, repository, dataBankRepository);
});

app.MapGet("/api/chat/session/{id}/export",
async (
    int id,
    ChatRepository repository,
    DataBankRepository dataBankRepository) =>
{
    return await ExportSessionInternal(id, null, null, null, null, repository, dataBankRepository);
});

async Task<IResult> ExportSessionInternal(
    int id,
    int? targetFolderId,
    string? customTitle,
    string? customDescription,
    string? customUserName,
    ChatRepository repository,
    DataBankRepository dataBankRepository)
{
    var session = await repository.GetSession(id);

    if (session == null)
    {
        return Results.NotFound(new
        {
            error = "Session not found."
        });
    }

    var effectiveTitle = !string.IsNullOrWhiteSpace(customTitle) ? customTitle.Trim() : session.Title;

    var descriptionToUse = customDescription != null
        ? customDescription.Trim()
        : (session.Description ?? "").Trim();

    // Persist updated title and description to session record so it is remembered upon restore or re-export
    await repository.UpdateSession(session.Id, effectiveTitle, descriptionToUse);

    var effectiveDescription = !string.IsNullOrWhiteSpace(descriptionToUse)
        ? (descriptionToUse.Contains($"Exported session {session.Id}") ? descriptionToUse : $"{descriptionToUse} (Exported session {session.Id})")
        : $"Exported session {session.Id}";

    var messages = await repository.GetConversation(id);
    var userDisplayName = !string.IsNullOrWhiteSpace(customUserName) ? customUserName.Trim() : "USER";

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

    <script src="https://cdn.tailwindcss.com"></script>

    <link rel="stylesheet"
          href="https://cdnjs.cloudflare.com/ajax/libs/highlight.js/11.9.0/styles/github.min.css">

    <script src="https://cdnjs.cloudflare.com/ajax/libs/highlight.js/11.9.0/highlight.min.js"></script>
    <script src="https://cdnjs.cloudflare.com/ajax/libs/highlight.js/11.9.0/languages/csharp.min.js"></script>

    <style>
        body {
            font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, sans-serif;
            background-color: #f8fafc;
        }

        .chat-container {
            max-width: 900px;
            margin: 0 auto;
            padding: 30px 20px;
        }

        .chat-header {
            border-bottom: 2px solid #e2e8f0;
            padding-bottom: 20px;
            margin-bottom: 30px;
        }

        .user-bubble {
            background-color: #f8fafc;
            border: 1px solid #e2e8f0;
            border-radius: 12px;
            padding: 16px;
            margin-bottom: 20px;
        }

        .ai-bubble {
            background-color: #ffffff;
            border: 1px solid #e2e8f0;
            border-radius: 12px;
            padding: 16px;
            margin-bottom: 20px;
            box-shadow: 0 1px 3px rgba(0,0,0,0.05);
        }

        pre code {
            border-radius: 8px;
            padding: 12px !important;
            font-size: 13px;
        }

        .meta-text {
            font-size: 12px;
            color: #64748b;
        }
    </style>
</head>
<body>
    <div class="chat-container">
""");

    // =========================================================
    // CHAT TITLE & METADATA
    // =========================================================

    html.AppendLine($"""
    <div class="chat-header">
        <h1 class="text-2xl font-bold text-slate-800">
            {HtmlEncode(effectiveTitle)}
        </h1>

        <div class="text-sm text-slate-600 mt-4">
            <div>Session ID: {session.Id}</div>
            <div>Created: {FormatExportDateTime(DateTime.Now)}</div>
""");

    if (!string.IsNullOrWhiteSpace(descriptionToUse))
    {
        html.AppendLine($"""
            <div>Description: {HtmlEncode(descriptionToUse)}</div>
    """);
    }

    html.AppendLine("""
        </div>
    </div>
""");

    // =========================================================
    // CHAT MESSAGES
    // =========================================================

    int qNum = 0;
    foreach (var message in messages)
    {
        if (!string.IsNullOrWhiteSpace(message.Question))
        {
            qNum++;
            html.AppendLine($"""
        <div class="user-bubble">
            <div style="display:flex;align-items:center;justify-content:space-between;gap:12px;margin-bottom:4px;">
                <span style="display:inline-flex;align-items:center;gap:6px;">
                    <span data-qa-badge="true" style="font-weight:700;font-size:11px;padding:1px 6px;border-radius:4px;background:#dbeafe;color:#2563eb;">Q{qNum}</span>
                    <span class="meta-text font-semibold text-blue-600">{HtmlEncode(userDisplayName)}</span>
                </span>
                <span class="meta-text text-xs">
                    {FormatExportDateTime(message.Timestamp)}
                </span>
            </div>

            <div class="text-slate-800 text-lg ">
                {HtmlEncode(StripHtmlTags(message.Question))}
            </div>
    """);

            if (message.Documents != null && message.Documents.Any())
            {
                html.AppendLine("""
            <div class="mt-3 pt-3 border-t border-slate-200">
                <div class="meta-text font-semibold mb-2">Attached Documents</div>
                <div class="flex flex-wrap gap-2">
""");

                foreach (var doc in message.Documents)
                {
                    html.AppendLine($"""
                    <span class="inline-flex items-center px-2 py-1 rounded text-xs bg-slate-200 text-slate-700">
                        📄 {HtmlEncode(doc.FileName)}
                    </span>
""");
                }

                html.AppendLine("""
                </div>
            </div>
""");
            }

            if (message.Images != null && message.Images.Any())
            {
                html.AppendLine("""
            <div class="mt-3 pt-3 border-t border-slate-200">
                <div class="meta-text font-semibold mb-2">Attached Images</div>
                <div class="flex flex-wrap gap-2">
""");

                foreach (var img in message.Images)
                {
                    html.AppendLine($"""
                    <span class="inline-flex items-center px-2 py-1 rounded text-xs bg-slate-200 text-slate-700">
                        🖼️ {HtmlEncode(img.FileName)}
                    </span>
""");
                }

                html.AppendLine("""
                </div>
            </div>
""");
            }

            html.AppendLine("        </div>");
        }

        var ansLabel = $"A{(qNum == 0 ? 1 : qNum)}";
        if (message.Responses != null && message.Responses.Any())
        {
            foreach (var resp in message.Responses)
            {
                var modelLabel = !string.IsNullOrWhiteSpace(resp.Model) ? resp.Model : "AI Assistant";
                var respTime = FormatExportDateTime(resp.CreatedAt ?? message.Timestamp);
                html.AppendLine($"""
        <div class="ai-bubble">
            <div style="display:flex;align-items:center;justify-content:space-between;gap:12px;margin-bottom:4px;">
                <span style="display:inline-flex;align-items:center;gap:6px;">
                    <span data-qa-badge="true" style="font-weight:700;font-size:11px;padding:1px 6px;border-radius:4px;background:#f3e8ff;color:#9333ea;">{ansLabel}</span>
                    <span class="meta-text font-semibold text-purple-600">AI Assistant ({HtmlEncode(modelLabel)})</span>
                </span>
                <span class="meta-text text-xs">{respTime}</span>
            </div>
            <div class="text-slate-800 text-sm whitespace-pre-wrap">{HtmlEncode(resp.Answer)}</div>
        </div>
""");
            }
        }
        else if (!string.IsNullOrWhiteSpace(message.Answer))
        {
            var modelLabel = !string.IsNullOrWhiteSpace(message.Model) ? message.Model : "AI Assistant";
            var respTime = FormatExportDateTime(message.AnswerTimestamp ?? message.Timestamp);
            html.AppendLine($"""
        <div class="ai-bubble">
            <div style="display:flex;align-items:center;justify-content:space-between;gap:12px;margin-bottom:4px;">
                <span style="display:inline-flex;align-items:center;gap:6px;">
                    <span data-qa-badge="true" style="font-weight:700;font-size:11px;padding:1px 6px;border-radius:4px;background:#f3e8ff;color:#9333ea;">{ansLabel}</span>
                    <span class="meta-text font-semibold text-purple-600">AI Assistant ({HtmlEncode(modelLabel)})</span>
                </span>
                <span class="meta-text text-xs">{respTime}</span>
            </div>
            <div class="text-slate-800 text-sm whitespace-pre-wrap">{HtmlEncode(message.Answer)}</div>
        </div>
""");
        }
    }

    // =========================================================
    // HTML FOOTER
    // =========================================================

    html.AppendLine("""
    </div>

    <script>
        document.addEventListener('DOMContentLoaded', () => {
            document.querySelectorAll('pre code').forEach((block) => {
                hljs.highlightElement(block);
            });
        });
    </script>
</body>
</html>
""");

    var htmlContent = html.ToString();

    // =========================================================
    // 1. CREATE TEMPORARY FILE
    // =========================================================

    var fileName = $"{SanitizeFileName(effectiveTitle)}.html";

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
        x.IsSession == true &&
        (x.MyRef == $"Exported session {session.Id}" || x.MyRef.Contains($"Exported session {session.Id}")));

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

    // =========================================================
    // 4. DETERMINE DESTINATION FOLDER
    // =========================================================

    if (targetFolderId == null || targetFolderId <= 0 || targetFolderId == sessionsRoot.Id)
    {
        return Results.BadRequest(new
        {
            error = "Cannot save session directly in the root Sessions folder. Please select a subfolder."
        });
    }

    var targetFolder = allItems.FirstOrDefault(x => x.Id == targetFolderId && x.Type == "Folder");
    if (targetFolder == null)
    {
        return Results.BadRequest(new
        {
            error = "Selected destination folder not found."
        });
    }

    var targetParentId = targetFolder.Id;
    var subName = SanitizeFileName(targetFolder.Name);
    var targetDirectory = Path.Combine(sessionsDirectory, subName);
    if (!Directory.Exists(targetDirectory))
    {
        Directory.CreateDirectory(targetDirectory);
    }

    // =========================================================
    // 5. SAVE HTML IN SELECTED FOLDER
    // =========================================================

    DataBankItem exportedFile;

    await using (var tempStream = File.OpenRead(tempFilePath))
    {
        exportedFile = await SaveDataBankFileAsync(
            dataBankRepository,
            tempStream,
            fileName,
            targetParentId,
            SanitizeFileName(effectiveTitle),
            effectiveDescription,
            true,
            targetDirectory);
    }

    // =========================================================
    // 6. CLEAN TEMPORARY FOLDER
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
    // 7. EXPORT COMPLETED
    // =========================================================

    await repository.SetSessionExported(id, false);

    return Results.Ok(new
    {
        success = true,
        message = "Session moved successfully to Session Vault.",
        fileName = fileName,
        path = exportedFile.Path
    });
}

app.MapPost("/api/chat/session/{id}/restore",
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
            success = false,
            message = "Session not found."
        });
    }

    var allItems = await dataBankRepository.GetAllItems();
    var sessionItem = allItems.FirstOrDefault(x =>
        x.IsSession == true &&
        (x.MyRef == $"Exported session {session.Id}" || (x.MyRef != null && x.MyRef.Contains($"Exported session {session.Id}"))));
    if (sessionItem != null)
    {
        var cleanDesc = System.Text.RegularExpressions.Regex.Replace(sessionItem.MyRef ?? "", @"\(?Exported session \d+\)?", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim();
        var effectiveTitle = !string.IsNullOrWhiteSpace(sessionItem.Name) ? sessionItem.Name.Trim() : session.Title;
        var effectiveDesc = !string.IsNullOrWhiteSpace(cleanDesc) ? cleanDesc : session.Description;
        await repository.UpdateSession(id, effectiveTitle, effectiveDesc);

        // Remove the restored session from the Session Vault
        var paths = await dataBankRepository.DeleteWithChildren(sessionItem.Id);
        foreach (var path in paths)
        {
            if (string.IsNullOrWhiteSpace(path)) continue;
            if (File.Exists(path))
            {
                try { File.Delete(path); } catch { }
            }
        }
    }

    await repository.SetSessionExported(id, true);

    return Results.Ok(new
    {
        success = true,
        message = "Session restored successfully."
    });
});

static IResult OpenUrlInDefaultBrowser(string targetUrl)
{
    try
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = targetUrl,
            UseShellExecute = true
        });
        return Results.Ok(new { success = true, url = targetUrl });
    }
    catch (Exception ex)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "cmd",
                    Arguments = $"/c start \"\" \"{targetUrl}\"",
                    CreateNoWindow = true,
                    UseShellExecute = false
                });
                return Results.Ok(new { success = true, url = targetUrl });
            }
        }
        catch { }

        return Results.BadRequest(new { success = false, error = $"Unable to open browser: {ex.Message}" });
    }
}

app.MapGet("/api/network/status", async (IHttpClientFactory httpClientFactory, CancellationToken requestCancellationToken) =>
{
    if (!System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable())
    {
        return Results.Ok(new { online = false });
    }

    var probeUrls = new[]
    {
        "https://develop.anzee.net/",
        "https://clients3.google.com/generate_204",
        "https://1.1.1.1/"
    };

    using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(requestCancellationToken);
    linkedCts.CancelAfter(TimeSpan.FromMilliseconds(2500));

    var client = httpClientFactory.CreateClient("network-probe");

    async Task<bool> ProbeAsync(string url)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Head, url);
            using var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, linkedCts.Token);
            return true;
        }
        catch
        {
            return false;
        }
    }

    var tasks = probeUrls.Select(ProbeAsync).ToList();
    while (tasks.Count > 0)
    {
        var completed = await Task.WhenAny(tasks);
        tasks.Remove(completed);
        if (await completed)
        {
            linkedCts.Cancel();
            return Results.Ok(new { online = true });
        }
    }

    return Results.Ok(new { online = false });
});

app.MapGet("/api/open-about", () => OpenUrlInDefaultBrowser("https://develop.anzee.net/about.html"));
app.MapGet("/api/open-license", () => OpenUrlInDefaultBrowser("http://develop.anzee.net/aaidk/license"));
app.MapGet("/api/open-qa", () => OpenUrlInDefaultBrowser("https://develop.anzee.net/aaidk/qa"));
app.MapGet("/api/open-privacy", () => OpenUrlInDefaultBrowser("https://develop.anzee.net/aaidk/privacy"));
app.MapGet("/api/open-terms", () => OpenUrlInDefaultBrowser("https://develop.anzee.net/aaidk/tc"));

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
    lastActivity = DateTime.UtcNow;
    if (!string.IsNullOrEmpty(tabId))
    {
        activeTabs[tabId] = DateTime.UtcNow;
    }
    return Results.Ok();
});

app.MapPost("/api/client-disconnected", (string? tabId, IHostApplicationLifetime lifetime) =>
{
    var disconnectTime = DateTime.UtcNow;
    Console.WriteLine($"Disconnect beacon received for tab: {tabId}");

    _ = Task.Run(async () =>
    {
        // 4-second grace period allows refreshed pages (F5) or navigation to re-ping
        await Task.Delay(4000);

        if (!string.IsNullOrEmpty(tabId))
        {
            if (activeTabs.TryGetValue(tabId, out var lastTabPing))
            {
                if (lastTabPing <= disconnectTime)
                {
                    activeTabs.TryRemove(tabId, out _);
                    Console.WriteLine($"Tab {tabId} closed. Remaining active tabs: {activeTabs.Count}");
                }
                else
                {
                    Console.WriteLine($"Tab {tabId} refreshed (ping received after disconnect beacon).");
                }
            }
            else
            {
                activeTabs.TryRemove(tabId, out _);
            }
        }

        // Only remove genuinely stale tabs (5+ minutes without ping, avoiding Chrome background tab throttling)
        var cutoff = DateTime.UtcNow - staleTabTimeout;
        foreach (var pair in activeTabs)
        {
            if (pair.Value < cutoff)
            {
                activeTabs.TryRemove(pair.Key, out _);
                Console.WriteLine($"Removed stale tab: {pair.Key}");
            }
        }

        if (activeTabs.IsEmpty)
        {
            bool isPaymentPending = paymentCheckoutInitiatedAt.HasValue &&
                (DateTime.UtcNow - paymentCheckoutInitiatedAt.Value) < TimeSpan.FromMinutes(30);

            if (!isPaymentPending)
            {
                Console.WriteLine("All client tabs closed. Stopping all llama-server engines and exiting application...");
                ShutdownAllChildProcesses();
                try { lifetime.StopApplication(); } catch { }
                Environment.Exit(0);
            }
            else
            {
                Console.WriteLine("All client tabs closed or navigated away, but payment checkout is pending. Keeping application running.");
            }
        }
    });

    return Results.Ok();
});

app.MapPost("/api/app/shutdown", async (HttpContext context, IHostApplicationLifetime lifetime) =>
{
    string? token = context.Request.Query["token"].FirstOrDefault();
    string? title = context.Request.Query["title"].FirstOrDefault();

    if (string.IsNullOrEmpty(token) && context.Request.HasJsonContentType())
    {
        try
        {
            using var doc = await System.Text.Json.JsonDocument.ParseAsync(context.Request.Body);
            if (doc.RootElement.TryGetProperty("token", out var tokEl)) token = tokEl.GetString();
            if (doc.RootElement.TryGetProperty("title", out var titleEl)) title = titleEl.GetString();
        }
        catch { }
    }

    Console.WriteLine($"User confirmed logout (token={token}, title={title}). Closing browser and stopping application...");
    _ = Task.Run(async () =>
    {
        WindowManager.CloseApplicationWindows(token, title);
        await Task.Delay(400);
        ShutdownAllChildProcesses();
        try { lifetime.StopApplication(); } catch { }
        Environment.Exit(0);
    });

    return Results.Ok(new { success = true, message = "Application shutting down." });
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

app.MapPost("/api/engine/start", async (HardwareAdvisorService hardwareAdvisor, CancellationToken cancellationToken) =>
{
    var config = LoadConfig();

    if (string.IsNullOrWhiteSpace(config.ModelPath) || !File.Exists(config.ModelPath))
    {
        return Results.BadRequest(new { error = "Choose a downloaded .gguf model file first." });
    }

    var plan = hardwareAdvisor.ComputeOptimalPlan(config.ModelPath);
    var effectiveConfig = config with
    {
        GpuLayers = plan.GpuLayers,
        ContextSize = plan.RecommendedContextSize
    };

    try
    {
        await File.WriteAllTextAsync(settingsPath, JsonSerializer.Serialize(effectiveConfig, JsonOptions.Indented), cancellationToken);
    }
    catch { }

    var port = engineRunner.GetOrAssignPort(effectiveConfig.ModelPath, effectiveConfig.Port);
    var result = engineRunner.StartModel(effectiveConfig, effectiveConfig.ModelPath, port);
    await Task.Delay(700, cancellationToken);

    return result.Success
        ? Results.Ok(new { status = engineRunner.GetStatus(effectiveConfig), message = result.Message, hardwarePlan = plan })
        : Results.BadRequest(new { error = result.Message, hardwarePlan = plan });
});

app.MapGet("/api/system/hardware", (HardwareAdvisorService hardwareAdvisor) =>
{
    var hw = hardwareAdvisor.DetectHardware();
    return Results.Ok(hw);
});

app.MapGet("/api/system/os", () =>
{
    string osName = "Windows";
    if (OperatingSystem.IsWindows())
    {
        var v = Environment.OSVersion.Version;
        if (v.Major >= 10)
        {
            osName = v.Build >= 22000 ? "Windows 11" : "Windows 10";
        }
        else if (v.Major == 6)
        {
            osName = v.Minor switch
            {
                3 => "Windows 8.1",
                2 => "Windows 8",
                1 => "Windows 7",
                _ => "Windows"
            };
        }
    }
    else if (OperatingSystem.IsMacOS())
    {
        osName = "macOS";
    }
    else if (OperatingSystem.IsLinux())
    {
        osName = "Linux";
    }

    return Results.Ok(new { os = osName, label = $"{osName} Detected" });
});

app.MapPost("/api/engine/auto-select", async (
    AutoSelectHardwareRequest request,
    HardwareAdvisorService hardwareAdvisor,
    CancellationToken cancellationToken) =>
{
    var requestedPath = (request.ModelPath ?? string.Empty).Trim();
    var resolvedPath = requestedPath;

    if (!string.IsNullOrWhiteSpace(requestedPath) && !File.Exists(resolvedPath))
    {
        var candidate = Path.Combine(modelsDirectory, Path.GetFileName(requestedPath));
        if (File.Exists(candidate))
        {
            resolvedPath = candidate;
        }
    }

    var plan = hardwareAdvisor.ComputeOptimalPlan(
        string.IsNullOrWhiteSpace(resolvedPath) ? requestedPath : resolvedPath,
        request.SizeBytes);

    if (request.ApplyConfig && !string.IsNullOrWhiteSpace(resolvedPath) && File.Exists(resolvedPath))
    {
        var curConfig = LoadConfig();
        var updatedConfig = curConfig with
        {
            ModelPath = resolvedPath,
            GpuLayers = plan.GpuLayers,
            ContextSize = plan.RecommendedContextSize
        };

        try
        {
            await File.WriteAllTextAsync(
                settingsPath,
                JsonSerializer.Serialize(updatedConfig, JsonOptions.Indented),
                cancellationToken);
        }
        catch { }

        // If this model is already running under a different GPU layer count, restart it smoothly
        engineRunner.RestartIfRunningWithDifferentGpuLayers(updatedConfig, resolvedPath);
    }

    return Results.Ok(plan);
});

app.MapPost("/api/engine/stop", () =>
{
    engineRunner.Stop();
    return Results.Ok(new { status = "stopped" });
});

app.MapGet("/api/models", (HardwareAdvisorService hardwareAdvisor) =>
{
    var config = LoadConfig();
    var searchDirs = GetAllModelDirectories(modelsDirectory);

    var files = searchDirs
        .SelectMany(dir => Directory.EnumerateFiles(dir, "*.gguf", SearchOption.AllDirectories))
        .Where(path =>
            !Path.GetFileName(path)
                .Contains("mmproj", StringComparison.OrdinalIgnoreCase))
        .GroupBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase)
        .Select(g => CreateModelInfo(g.First()))
        .ToList();

    if (!string.IsNullOrWhiteSpace(config.ModelPath) && File.Exists(config.ModelPath) &&
        files.All(model => !Path.GetFileName(model.Path).Equals(Path.GetFileName(config.ModelPath), StringComparison.OrdinalIgnoreCase)))
    {
        files.Add(CreateModelInfo(config.ModelPath));
    }

    // Order installed models by the same hardware priority algorithm (1st priority GPU closest largest -> RAM largest -> low memory)
    var effectiveHw = hardwareAdvisor.CreateRecommendationHardware(hardwareAdvisor.DetectHardware());
    var evaluated = files
        .Select(m => new
        {
            Model = m,
            Plan = hardwareAdvisor.ComputeOptimalPlan(m.Path, m.Size, effectiveHw)
        })
        .ToList();

    string? topGpuPath = null;
    if (effectiveHw.HasDedicatedGpu && effectiveHw.AvailableVramGb >= 3.0)
    {
        topGpuPath = evaluated
            .Where(x => !x.Plan.MemoryWarning && string.Equals(x.Plan.ExecutionMode, "gpu", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(x => x.Model.Size)
            .Select(x => x.Model.Path)
            .FirstOrDefault();
    }

    var ordered = evaluated
        .OrderByDescending(x => x.Model.Path == topGpuPath ? 1 : 0)
        .ThenByDescending(x => !x.Plan.MemoryWarning ? 1 : 0)
        .ThenByDescending(x => !x.Plan.MemoryWarning ? x.Model.Size : 0L)
        .ThenBy(x => x.Plan.MemoryWarning ? x.Model.Size : 0L)
        .Select(x => x.Model)
        .ToList();

    return Results.Ok(new { models = ordered });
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

app.MapGet("/api/models/recommended", (HardwareAdvisorService hardwareAdvisor) =>
{
    var effectiveHw = hardwareAdvisor.CreateRecommendationHardware(hardwareAdvisor.DetectHardware());

    var catalog = new[]
    {
        new
        {
            id = "llama-q4",
            name = "Llama 3.2 3B Instruct (Q4_K_M)",
            fileName = "Llama-3.2-3B-Instruct-Q4_K_M.gguf",
            size = "~2.0 GB",
            sizeBytes = 2_168_981_094L,
            minRam = "4 GB VRAM / RAM",
            licenseKey = "llama-q4",
            licenseName = "Llama 3.2 Community License",
            description = "Best overall reasoning and writing quality for everyday desktop workflows. Requires ~2.0 GB disk space and 4 GB RAM/VRAM.",
            defaultBadge = "Balanced",
            url = "https://huggingface.co/smarttasks/Llama-3.2-3B-Instruct-GGUF/resolve/main/Llama-3.2-3B-Instruct-Q4_K_M.gguf?download=true"
        },
        new
        {
            id = "llama-q8",
            name = "Llama 3.2 3B Instruct (Q8_0)",
            fileName = "Llama-3.2-3B-Instruct-Q8_0.gguf",
            size = "~3.4 GB",
            sizeBytes = 3_670_000_000L,
            minRam = "6 GB VRAM / RAM",
            licenseKey = "llama-q8",
            licenseName = "Llama 3.2 Community License",
            description = "Near-lossless 8-bit precision for sharper analysis, coding, and nuanced responses. Requires ~3.4 GB disk space and 6 GB RAM/VRAM.",
            defaultBadge = "High Accuracy",
            url = "https://huggingface.co/smarttasks/Llama-3.2-3B-Instruct-GGUF/resolve/main/Llama-3.2-3B-Instruct-Q8_0.gguf?download=true"
        },
        new
        {
            id = "qwen-35b",
            name = "Qwen 3.6 35B-A3B (MoE)",
            fileName = "Qwen3.6-35B-A3B-Q4_K_M.gguf",
            size = "~21.3 GB",
            sizeBytes = 22_870_000_000L,
            minRam = "24 GB VRAM / 32 GB RAM",
            licenseKey = "qwen-35b",
            licenseName = "Apache License 2.0",
            description = "Hybrid Mixture-of-Experts model (35B total, 3B active) for deep reasoning and complex workflows. Requires ~21.3 GB disk space and 24 GB VRAM or 32 GB RAM.",
            defaultBadge = "Powerhouse MoE",
            url = "https://huggingface.co/ggml-org/Qwen3.6-35B-A3B-GGUF/resolve/main/Qwen3.6-35B-A3B-Q4_K_M.gguf?download=true"
        },
        new
        {
            id = "tinyllama",
            name = "TinyLlama 1.1B Chat",
            fileName = "TinyLlama-1.1B-Chat-v1.0-Q3_K_M.gguf",
            size = "~548 MB",
            sizeBytes = 574_619_648L,
            minRam = "2 GB VRAM / RAM",
            licenseKey = "tinyllama",
            licenseName = "Apache License 2.0",
            description = "Ultra-fast responses ideal for older laptops or low-memory devices. Requires only ~548 MB disk space and 2 GB RAM.",
            defaultBadge = "Fast & Lightweight",
            url = "https://huggingface.co/tensorblock/TinyLlama-1.1B-Chat-v1.0-GGUF/resolve/main/TinyLlama-1.1B-Chat-v1.0-Q3_K_M.gguf?download=true"
        }
    };

    var evaluated = catalog
        .Select(m => new
        {
            Model = m,
            Plan = hardwareAdvisor.ComputeOptimalPlan(m.fileName, m.sizeBytes, effectiveHw)
        })
        .ToList();

    // 1st Priority: Dedicated GPU VRAM (when GPU has >= 3 GB VRAM so a real standard model fits).
    // Pick the LARGEST model (highest accuracy, closest to available GPU VRAM without exceeding it) as #1!
    string? topGpuModelId = null;
    if (effectiveHw.HasDedicatedGpu && effectiveHw.AvailableVramGb >= 3.0)
    {
        topGpuModelId = evaluated
            .Where(x => !x.Plan.MemoryWarning && string.Equals(x.Plan.ExecutionMode, "gpu", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(x => x.Model.sizeBytes)
            .Select(x => x.Model.id)
            .FirstOrDefault();
    }

    // Priority ordering:
    // 1. Best GPU-fit model (largest model fitting dedicated VRAM) at #1 when GPU has >= 3 GB VRAM
    // 2. All other runnable models (GPU, Hybrid GPU+RAM, or System RAM) sorted by LARGER model size (higher accuracy) first
    //    (if VRAM isn't enough for standard models, System RAM automatically drives the top recommendation!)
    // 3. Low-memory models (exceeding both VRAM & RAM) at the bottom, smallest first
    var ranked = evaluated
        .OrderByDescending(x => x.Model.id == topGpuModelId ? 1 : 0)
        .ThenByDescending(x => !x.Plan.MemoryWarning ? 1 : 0)
        .ThenByDescending(x => !x.Plan.MemoryWarning ? x.Model.sizeBytes : 0L)
        .ThenBy(x => x.Plan.MemoryWarning ? x.Model.sizeBytes : 0L)
        .Select((x, idx) => new
        {
            x.Model.id,
            x.Model.name,
            x.Model.fileName,
            x.Model.size,
            x.Model.sizeBytes,
            x.Model.minRam,
            x.Model.licenseKey,
            x.Model.licenseName,
            x.Model.description,
            badge = idx == 0 ? "Recommended" : x.Model.defaultBadge,
            priorityRank = idx + 1,
            x.Model.url,
            hardwarePlan = x.Plan
        })
        .ToList();

    return Results.Ok(new
    {
        hardware = effectiveHw,
        models = ranked
    });
});

app.MapGet("/api/models/download-status", (string fileName) =>
{
    var safeName = MakeSafeFileName(fileName);
    if (!safeName.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase))
    {
        safeName += ".gguf";
    }

    if (activeModelDownloads.TryGetValue(safeName, out var prog))
    {
        return Results.Ok(prog);
    }

    var targetPath = Path.Combine(modelsDirectory, safeName);
    if (File.Exists(targetPath))
    {
        var fi = new FileInfo(targetPath);
        return Results.Ok(new ModelDownloadProgress
        {
            FileName = safeName,
            DownloadedBytes = fi.Length,
            TotalBytes = fi.Length,
            Percent = 100,
            Status = "completed"
        });
    }

    return Results.Ok(new ModelDownloadProgress
    {
        FileName = safeName,
        Status = "idle"
    });
});

app.MapPost("/api/models/download-v2", async (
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
    var tempPath = targetPath + ".download";

    var progress = activeModelDownloads.GetOrAdd(fileName, f => new ModelDownloadProgress { FileName = f });
    if (progress.Status == "downloading")
    {
        return Results.Ok(new { message = "Download is already in progress", fileName, progress });
    }

    progress.Status = "downloading";
    progress.Error = null;
    progress.DownloadedBytes = 0;
    progress.Percent = 0;

    var dlCts = new CancellationTokenSource();
    if (activeModelDownloadCts.TryRemove(fileName, out var oldCts))
    {
        try { oldCts.Cancel(); oldCts.Dispose(); } catch { }
    }
    activeModelDownloadCts[fileName] = dlCts;
    var dlToken = dlCts.Token;

    _ = Task.Run(async () =>
    {
        try
        {
            var client = httpClientFactory.CreateClient("model-downloader");
            using var reqMsg = new HttpRequestMessage(HttpMethod.Get, uri);
            reqMsg.Headers.UserAgent.ParseAdd("AnzeePrivateAI/2.0");

            using var response = await client.SendAsync(reqMsg, HttpCompletionOption.ResponseHeadersRead, dlToken);
            response.EnsureSuccessStatusCode();

            var totalBytes = response.Content.Headers.ContentLength ?? -1L;
            progress.TotalBytes = totalBytes;

            Directory.CreateDirectory(modelsDirectory);
            if (File.Exists(tempPath)) File.Delete(tempPath);

            await using var remote = await response.Content.ReadAsStreamAsync(dlToken);
            await using (var file = File.Create(tempPath))
            {
                var buffer = new byte[128 * 1024];
                int bytesRead;
                long totalRead = 0;

                while ((bytesRead = await remote.ReadAsync(buffer, 0, buffer.Length, dlToken)) > 0)
                {
                    await file.WriteAsync(buffer.AsMemory(0, bytesRead), dlToken);
                    totalRead += bytesRead;
                    progress.DownloadedBytes = totalRead;
                    if (totalBytes > 0)
                    {
                        progress.Percent = (int)Math.Min(100, Math.Round((double)totalRead * 100 / totalBytes));
                    }
                }

                await file.FlushAsync(dlToken);
            }

            if (File.Exists(targetPath)) File.Delete(targetPath);
            File.Move(tempPath, targetPath);

            var finalLength = new FileInfo(targetPath).Length;
            progress.Status = "completed";
            progress.Percent = 100;
            progress.DownloadedBytes = finalLength;
            progress.TotalBytes = finalLength;

            try
            {
                var curConfig = LoadConfig();
                if (string.IsNullOrWhiteSpace(curConfig.ModelPath) || !File.Exists(curConfig.ModelPath))
                {
                    var updatedConfig = curConfig with { ModelPath = targetPath };
                    File.WriteAllText(settingsPath, JsonSerializer.Serialize(updatedConfig, JsonOptions.Indented));
                }
            }
            catch { }
        }
        catch (OperationCanceledException)
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
            progress.Status = "cancelled";
            progress.Percent = 0;
            progress.DownloadedBytes = 0;
            progress.Error = null;
        }
        catch (Exception ex)
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
            if (dlToken.IsCancellationRequested)
            {
                progress.Status = "cancelled";
                progress.Percent = 0;
                progress.DownloadedBytes = 0;
                progress.Error = null;
            }
            else
            {
                progress.Status = "failed";
                progress.Error = ex.Message;
            }
        }
        finally
        {
            if (activeModelDownloadCts.TryRemove(fileName, out var removedCts))
            {
                try { removedCts.Dispose(); } catch { }
            }
        }
    });

    return Results.Ok(new { message = "Download initiated", fileName, progress });
});

app.MapPost("/api/models/download-cancel", (ModelDownloadCancelRequest request) =>
{
    if (string.IsNullOrWhiteSpace(request?.FileName))
    {
        return Results.BadRequest(new { success = false, error = "fileName is required." });
    }

    var safeName = MakeSafeFileName(request.FileName);
    if (!safeName.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase))
    {
        safeName += ".gguf";
    }

    if (activeModelDownloadCts.TryRemove(safeName, out var cts))
    {
        try { cts.Cancel(); } catch { }
        try { cts.Dispose(); } catch { }
    }

    if (activeModelDownloads.TryGetValue(safeName, out var prog))
    {
        prog.Status = "cancelled";
        prog.Percent = 0;
        prog.DownloadedBytes = 0;
        prog.Error = null;
    }

    var tempPath = Path.Combine(modelsDirectory, safeName + ".download");
    try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }

    return Results.Ok(new { success = true, fileName = safeName, status = "cancelled" });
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
        ".jpg" => "image/jpeg",
        ".jpeg" => "image/jpeg",
        ".png" => "image/png",
        ".bmp" => "image/bmp",
        ".gif" => "image/gif",
        ".webp" => "image/webp",
        _ => "application/octet-stream"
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
        ".pdf" => "application/pdf",

        ".doc" => "application/msword",

        ".docx" =>
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",

        ".xls" => "application/vnd.ms-excel",

        ".xlsx" =>
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",

        ".txt" => "text/plain",

        ".csv" => "text/csv",

        ".md" => "text/markdown",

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
async (int id, DataBankItem patch, DataBankRepository dataBankRepository, ChatRepository chatRepository) =>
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

    var isItemSession = existing.IsSession || patch.IsSession || existing.FileExtension == ".html" || (existing.MyRef ?? "").Contains("Exported session");
    int sessionId = 0;
    if (isItemSession)
    {
        var match = System.Text.RegularExpressions.Regex.Match(existing.MyRef ?? "", @"Exported session (\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (match.Success && int.TryParse(match.Groups[1].Value, out var sId))
        {
            sessionId = sId;
        }
        else if (!string.IsNullOrWhiteSpace(patch.MyRef))
        {
            var pMatch = System.Text.RegularExpressions.Regex.Match(patch.MyRef, @"Exported session (\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (pMatch.Success && int.TryParse(pMatch.Groups[1].Value, out var psId))
            {
                sessionId = psId;
            }
        }
    }

    if (isItemSession && sessionId > 0)
    {
        var cleanDesc = System.Text.RegularExpressions.Regex.Replace(patch.MyRef ?? "", @"\(?Exported session \d+\)?", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim();
        existing.MyRef = !string.IsNullOrWhiteSpace(cleanDesc)
            ? $"{cleanDesc} (Exported session {sessionId})"
            : $"Exported session {sessionId}";

        await chatRepository.UpdateSession(sessionId, existing.Name, cleanDesc);
    }
    else
    {
        existing.MyRef = patch.MyRef;
    }

    if (!string.IsNullOrWhiteSpace(patch.AttachedBy))
    {
        existing.AttachedBy = patch.AttachedBy;
    }
    else if (string.IsNullOrWhiteSpace(existing.AttachedBy))
    {
        existing.AttachedBy = Environment.MachineName;
    }
    existing.IsSession = existing.IsSession || patch.IsSession;

    await dataBankRepository.UpdateItem(existing);

    if (!string.IsNullOrWhiteSpace(existing.Path) &&
        File.Exists(existing.Path) &&
        string.Equals(existing.FileExtension, ".html", StringComparison.OrdinalIgnoreCase))
    {
        var htmlContent = await File.ReadAllTextAsync(existing.Path);
        var updatedHtml = SyncExportedHtmlTitle(htmlContent, existing.Name);
        if (updatedHtml != htmlContent)
        {
            await File.WriteAllTextAsync(existing.Path, updatedHtml, Encoding.UTF8);
        }
    }

    return Results.Ok(existing);
});

// POST restore session by DataBankItem id
app.MapPost("/api/databank/items/{id}/restore",
async (int id, DataBankRepository dataBankRepository, ChatRepository chatRepository) =>
{
    var item = await dataBankRepository.GetItem(id);
    if (item == null)
        return Results.NotFound(new { success = false, message = "Item not found." });

    int sessionId = 0;
    var match = System.Text.RegularExpressions.Regex.Match(item.MyRef ?? "", @"Exported session (\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    if (match.Success && int.TryParse(match.Groups[1].Value, out var sId))
    {
        sessionId = sId;
    }
    else if (!string.IsNullOrWhiteSpace(item.Path) && File.Exists(item.Path))
    {
        try
        {
            var content = await File.ReadAllTextAsync(item.Path);
            var fileMatch = System.Text.RegularExpressions.Regex.Match(content, @"Session ID:\s*(\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (fileMatch.Success && int.TryParse(fileMatch.Groups[1].Value, out var fsId))
            {
                sessionId = fsId;
            }
        }
        catch { }
    }

    if (sessionId <= 0)
    {
        return Results.BadRequest(new { success = false, message = "Could not determine the session ID." });
    }

    var session = await chatRepository.GetSession(sessionId);
    if (session == null)
    {
        return Results.NotFound(new { success = false, message = "Session not found." });
    }

    var cleanDesc = System.Text.RegularExpressions.Regex.Replace(item.MyRef ?? "", @"\(?Exported session \d+\)?", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim();
    var effectiveTitle = !string.IsNullOrWhiteSpace(item.Name) ? item.Name.Trim() : session.Title;
    var effectiveDesc = !string.IsNullOrWhiteSpace(cleanDesc) ? cleanDesc : session.Description;

    await chatRepository.UpdateSession(sessionId, effectiveTitle, effectiveDesc);
    await chatRepository.SetSessionExported(sessionId, true);

    // Remove the restored session from the Session Vault
    var paths = await dataBankRepository.DeleteWithChildren(id);
    foreach (var path in paths)
    {
        if (string.IsNullOrWhiteSpace(path)) continue;
        if (File.Exists(path))
        {
            try { File.Delete(path); } catch { }
        }
    }

    return Results.Ok(new { success = true, sessionId = sessionId, message = "Session restored successfully." });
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
async (int id, string? userName, string? format, DataBankRepository dataBankRepository) =>
{
    var item = await dataBankRepository.GetItem(id);
    if (item == null || string.IsNullOrWhiteSpace(item.Path) || !File.Exists(item.Path))
        return Results.NotFound(new { error = "File not found." });

    var mimeType = item.FileExtension.ToLowerInvariant() switch
    {
        ".pdf" => "application/pdf",
        ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        ".txt" => "text/plain",
        ".csv" => "text/csv",
        ".md" => "text/markdown",
        ".png" => "image/png",
        ".jpg" => "image/jpeg",
        ".jpeg" => "image/jpeg",
        ".gif" => "image/gif",
        ".webp" => "image/webp",
        ".json" => "application/json",
        ".html" => "text/html",
        ".js" => "text/javascript",
        _ => "application/octet-stream"
    };

    var isPdfRequest = string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase);
    var downloadName = item.Name + (isPdfRequest ? ".pdf" : item.FileExtension);

    if (string.Equals(item.FileExtension, ".html", StringComparison.OrdinalIgnoreCase))
    {
        var htmlContent = await File.ReadAllTextAsync(item.Path);
        var syncedHtml = SyncExportedHtmlTitle(htmlContent, item.Name);
        syncedHtml = SyncExportedHtmlHeaderTimes(syncedHtml, DateTime.Now);
        syncedHtml = SyncExportedHtmlDateTimes(syncedHtml);
        syncedHtml = SyncExportedHtmlQaLabels(syncedHtml);
        if (!string.IsNullOrWhiteSpace(userName))
        {
            syncedHtml = SyncExportedHtmlUserLabel(syncedHtml, userName);
        }

        if (isPdfRequest)
        {
            var pdfBytes = await ConvertHtmlToPdfAsync(syncedHtml);
            if (pdfBytes != null && pdfBytes.Length > 0)
            {
                return Results.File(pdfBytes, "application/pdf", downloadName);
            }
            return Results.Problem("Failed to generate PDF from exported HTML.", statusCode: 500);
        }

        return Results.File(Encoding.UTF8.GetBytes(syncedHtml), mimeType, downloadName);
    }

    var bytes = await File.ReadAllBytesAsync(item.Path);
    return Results.File(bytes, mimeType, downloadName);
});

// GET parsed messages of a DataBank session HTML item
app.MapGet("/api/databank/items/{id}/messages",
async (int id, string? userName, DataBankRepository dataBankRepository, ChatRepository chatRepository) =>
{
    var item = await dataBankRepository.GetItem(id);
    if (item == null)
        return Results.NotFound(new { error = "Item not found." });

    var messages = await GetVaultItemMessagesAsync(item, chatRepository, userName);
    return Results.Ok(new { id = item.Id, title = item.Name, messages });
});

// POST generate PDF for only the checked messages of a DataBank session item
app.MapPost("/api/databank/items/{id}/pdf",
async (int id, VaultPdfSelectionRequest req, DataBankRepository dataBankRepository, ChatRepository chatRepository) =>
{
    var item = await dataBankRepository.GetItem(id);
    if (item == null)
        return Results.NotFound(new { error = "Item not found." });

    var allMessages = await GetVaultItemMessagesAsync(item, chatRepository, req.UserName);
    var selectedSet = req.Indices != null && req.Indices.Length > 0
        ? new HashSet<int>(req.Indices)
        : null;

    var selectedMessages = selectedSet != null
        ? allMessages.Where(m => selectedSet.Contains(m.Index)).ToList()
        : allMessages;

    if (selectedMessages.Count == 0)
        return Results.BadRequest(new { error = "No messages selected." });

    var html = BuildHtmlForSelectedMessages(item.Name, selectedMessages);
    var pdfBytes = await ConvertHtmlToPdfAsync(html);
    if (pdfBytes == null || pdfBytes.Length == 0)
        return Results.Problem("Failed to generate PDF.", statusCode: 500);

    return Results.File(pdfBytes, "application/pdf", item.Name + ".pdf");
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

    var requestedPath = !string.IsNullOrWhiteSpace(request.ModelPath)
        ? request.ModelPath
        : config.ModelPath;

    string modelPath = requestedPath;

    if (!File.Exists(modelPath))
    {
        var fileName = Path.GetFileName(requestedPath);
        foreach (var dir in GetAllModelDirectories(modelsDirectory))
        {
            var candidate = Path.Combine(dir, fileName);
            if (File.Exists(candidate))
            {
                modelPath = candidate;
                break;
            }
        }

        if (!File.Exists(modelPath) && !string.IsNullOrWhiteSpace(config.ModelPath) && File.Exists(config.ModelPath))
        {
            modelPath = config.ModelPath;
        }

        if (!File.Exists(modelPath))
        {
            foreach (var dir in GetAllModelDirectories(modelsDirectory))
            {
                var fallback = Directory.EnumerateFiles(dir, "*.gguf", SearchOption.AllDirectories)
                    .FirstOrDefault(f => !Path.GetFileName(f).Contains("mmproj", StringComparison.OrdinalIgnoreCase));
                if (!string.IsNullOrWhiteSpace(fallback))
                {
                    modelPath = fallback;
                    break;
                }
            }
        }
    }

    if (string.IsNullOrWhiteSpace(modelPath) || !File.Exists(modelPath))
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsJsonAsync(new { error = "No valid GGUF model file found. Please check your Models folder." }, cancellationToken);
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

    EngineConfig effectiveConfig;
    if (engineRunner.IsModelRunning(modelPath))
    {
        // Reuse the already-running healthy engine without recomputing/restarting on every message
        effectiveConfig = config;
    }
    else
    {
        var hardwareAdvisor = context.RequestServices.GetRequiredService<HardwareAdvisorService>();
        var autoPlan = hardwareAdvisor.ComputeOptimalPlan(modelPath);
        effectiveConfig = config with
        {
            GpuLayers = autoPlan.GpuLayers,
            ContextSize = autoPlan.RecommendedContextSize
        };
        Console.WriteLine($"[AutoHardware] {autoPlan.Reason}");
    }

    var startResult = engineRunner.StartModel(effectiveConfig, modelPath, port);
    if (!startResult.Success)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsJsonAsync(new { error = startResult.Message }, cancellationToken);
        return;
    }

    // Ensure the engine is fully loaded and ready before proxying the request
    using (var client = httpClientFactory.CreateClient("local-engine"))
    {
        client.Timeout = TimeSpan.FromSeconds(2);
        var ready = false;
        var maxWaitSeconds = 60;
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
                // Ignore connection exceptions during model load
            }

            if (!ready)
            {
                await Task.Delay(300, cancellationToken);
            }
        }

        if (!ready)
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            await context.Response.WriteAsJsonAsync(new { error = "The local AI engine is taking too long to start or is not responding. Please try again." }, cancellationToken);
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

    string kbSearchQuery = latestUserMessage?.Content ?? string.Empty;
    if (request.Messages != null && request.Messages.Length > 1)
    {
        var prevUser = request.Messages
            .Where(m => string.Equals(m.Role, "user", StringComparison.OrdinalIgnoreCase))
            .Select(m => m.Content)
            .Where(c => !string.IsNullOrWhiteSpace(c) && c != latestUserMessage?.Content)
            .LastOrDefault();

        if (!string.IsNullOrWhiteSpace(prevUser))
        {
            kbSearchQuery = $"{prevUser} {kbSearchQuery}";
        }
    }

    var knowledgeContext = request.UseKnowledgeContext
        ? await knowledgeRepository.BuildContextPromptAsync(kbSearchQuery)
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

Answer the user's query using your general AI knowledge. Any Knowledge Base or document context provided to you serves as supplemental reference to enrich, detail, or verify your response.

Guidelines:
1. Use your comprehensive general AI knowledge as the primary source for generating complete, helpful answers.
2. Synthesize your general knowledge with any relevant Knowledge Base context provided.
3. Do not limit your answer strictly to Knowledge Base snippets unless the user explicitly requests to rely strictly on attached documents or knowledge base.
4. Always provide accurate, helpful, and contextually rich responses.";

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
// LICENSING API ENDPOINTS (PROXIED TO SECURE CLOUD SERVER)
// ══════════════════════════════════════════════════════════════════

var cloudServerBaseUrl = Environment.GetEnvironmentVariable("ANZEE_CLOUD_URL") ?? "https://aihub.api.awdspark.com";

/// <summary>GET /api/license/status — quick machine-level license check.</summary>
app.MapGet("/api/license/status", (LicenseService licenseService) =>
{
    var result = licenseService.CheckLicense();
    return Results.Ok(new { licensed = result.IsValid, hint = result.Reason });
});

app.MapPost("/api/license/register", async (RegisterRequest request, IHttpClientFactory httpClientFactory) =>
{
    try
    {
        var client = httpClientFactory.CreateClient();
        var serverUrl = $"{cloudServerBaseUrl}/api/license/register";
        var response = await client.PostAsJsonAsync(serverUrl, request);
        var json = await response.Content.ReadAsStringAsync();
        return Results.Content(json, "application/json", statusCode: (int)response.StatusCode);
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { success = false, error = $"Server connection error: {ex.Message}" });
    }
});

app.MapGet("/api/license/check-email", async (string email, IHttpClientFactory httpClientFactory, ChatDatabase chatDb) =>
{
    var cleanEmail = email?.Trim().ToLowerInvariant() ?? "";
    string? cloudJson = null;
    int cloudStatusCode = 200;

    try
    {
        var client = httpClientFactory.CreateClient();
        var machineId = CryptoService.GetProcessorId();
        var serverUrl = $"{cloudServerBaseUrl}/api/license/check-email?email={Uri.EscapeDataString(cleanEmail)}&machineId={Uri.EscapeDataString(machineId)}";
        var response = await client.GetAsync(serverUrl);
        cloudStatusCode = (int)response.StatusCode;
        cloudJson = await response.Content.ReadAsStringAsync();

        if (response.IsSuccessStatusCode && !string.IsNullOrWhiteSpace(cloudJson))
        {
            using var doc = JsonDocument.Parse(cloudJson);
            if (doc.RootElement.TryGetProperty("user", out var u) && u.ValueKind == JsonValueKind.Object)
            {
                return Results.Content(cloudJson, "application/json", statusCode: cloudStatusCode);
            }
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[CheckEmail] Cloud check error: {ex.Message}");
    }

    // Fallback: check local SQLite database LicenseUsers table
    try
    {
        using var conn = chatDb.OpenConnection();
        var localUser = await conn.QueryFirstOrDefaultAsync<dynamic>(
            @"SELECT CusId, FirstName, LastName, Cname, Email, PostalCode, ContactNum, Country, Street1, Street2, City
              FROM LicenseUsers
              WHERE LOWER(Email) = @Email
              ORDER BY Id DESC
              LIMIT 1",
            new { Email = cleanEmail });

        if (localUser != null)
        {
            string fName = (string?)localUser.FirstName ?? "";
            string lName = (string?)localUser.LastName ?? "";
            string cname = (string?)localUser.Cname ?? "";
            if (string.IsNullOrWhiteSpace(fName) && !string.IsNullOrWhiteSpace(cname))
            {
                var parts = cname.Split(' ');
                fName = parts[0];
                lName = parts.Length > 1 ? string.Join(" ", parts.Skip(1)) : "";
            }

            return Results.Ok(new
            {
                available = false,
                exists = true,
                user = new
                {
                    cusId = (string?)localUser.CusId,
                    name = !string.IsNullOrWhiteSpace(cname) ? cname : $"{fName} {lName}".Trim(),
                    firstName = fName,
                    lastName = lName,
                    contactNum = (string?)localUser.ContactNum,
                    country = (string?)localUser.Country,
                    postalCode = (string?)localUser.PostalCode,
                    street1 = (string?)localUser.Street1,
                    street2 = (string?)localUser.Street2,
                    city = (string?)localUser.City
                }
            });
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[CheckEmail] Local SQLite query error: {ex.Message}");
    }

    if (!string.IsNullOrWhiteSpace(cloudJson))
    {
        return Results.Content(cloudJson, "application/json", statusCode: cloudStatusCode);
    }

    return Results.Ok(new { available = true });
});

app.MapPost("/api/license/activate", async (ActivateRequest request, IHttpClientFactory httpClientFactory) =>
{
    if (string.IsNullOrWhiteSpace(request.UnlockKey))
        return Results.BadRequest(new ApiResponse(false, Error: "Unlock key is required."));

    try
    {
        var client = httpClientFactory.CreateClient();
        var machineId = CryptoService.GetProcessorId();
        var serverUrl = $"{cloudServerBaseUrl}/api/license/activate";
        var response = await client.PostAsJsonAsync(serverUrl, new
        {
            UnlockKey = request.UnlockKey,
            MachineId = machineId
        });

        var jsonStr = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            return Results.Content(jsonStr, "application/json", statusCode: (int)response.StatusCode);
        }

        using var doc = System.Text.Json.JsonDocument.Parse(jsonStr);
        var root = doc.RootElement;
        string? licenseKey = null;
        if (root.TryGetProperty("licenseKey", out var lk1)) licenseKey = lk1.GetString();
        else if (root.TryGetProperty("LicenseKey", out var lk2)) licenseKey = lk2.GetString();

        if (!string.IsNullOrWhiteSpace(licenseKey))
        {
            var licPath = Path.Combine(AppContext.BaseDirectory, "license.lic");
            await File.WriteAllTextAsync(licPath, licenseKey);

            // Sync exact user record to local SQLite database
            var parts = licenseKey.Split('|');
            if (parts.Length > 0 && !string.IsNullOrWhiteSpace(parts[0]))
            {
                var email = parts[0].Trim();
                try
                {
                    var chatDb = app.Services.GetRequiredService<ChatDatabase>();
                    var synced = await SyncLicenseUserToSqliteAsync(email, chatDb, httpClientFactory, cloudServerBaseUrl);
                    if (!synced.Synced)
                    {
                        var checkUrl = $"{cloudServerBaseUrl}/api/license/check-email?email={Uri.EscapeDataString(email)}";
                        var checkRes = await client.GetAsync(checkUrl);
                        if (checkRes.IsSuccessStatusCode)
                        {
                            var json = await checkRes.Content.ReadAsStringAsync();
                            using var docUser = JsonDocument.Parse(json);
                            if (docUser.RootElement.TryGetProperty("user", out var u) && u.ValueKind == JsonValueKind.Object)
                            {
                                string fName = u.TryGetProperty("firstName", out var fn) ? (fn.GetString() ?? "") : "";
                                string lName = u.TryGetProperty("lastName", out var ln) ? (ln.GetString() ?? "") : "";
                                string name = u.TryGetProperty("name", out var nm) ? (nm.GetString() ?? "") : "";
                                if (string.IsNullOrWhiteSpace(fName) && !string.IsNullOrWhiteSpace(name))
                                {
                                    var nParts = name.Trim().Split(' ');
                                    fName = nParts[0];
                                    lName = nParts.Length > 1 ? string.Join(" ", nParts.Skip(1)) : "";
                                }
                                string cname = $"{fName}{lName.FirstOrDefault()}".Trim();
                                if (string.IsNullOrWhiteSpace(cname)) cname = name;

                                using var conn = chatDb.OpenConnection();
                                await conn.ExecuteAsync(
                                    @"INSERT INTO LicenseUsers (FirstName, LastName, Cname, Email, IsLicensed, PaymentStatus, CreatedAt)
                                      VALUES (@FirstName, @LastName, @Cname, @Email, 1, 'Paid', @CreatedAt);",
                                    new
                                    {
                                        FirstName = fName,
                                        LastName = lName,
                                        Cname = cname,
                                        Email = email,
                                        CreatedAt = DateTime.UtcNow.ToString("o")
                                    });
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[Activate Sync] Failed to sync user details: {ex.Message}");
                }
            }

            // Immediately auto-start the local engine in the background so it's ready upon reaching chat
            _ = Task.Run(() =>
            {
                try
                {
                    var cfg = LoadConfig();
                    if (!string.IsNullOrWhiteSpace(cfg.ModelPath) && File.Exists(cfg.ModelPath))
                    {
                        var p = engineRunner.GetOrAssignPort(cfg.ModelPath, cfg.Port);
                        engineRunner.StartModel(cfg, cfg.ModelPath, p);
                    }
                }
                catch { }
            });

            return Results.Ok(new { success = true, redirect = "/" });
        }

        return Results.BadRequest(new { success = false, error = "Activation failed. Key payload missing." });
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { success = false, error = $"Server connection error: {ex.Message}" });
    }
});

// ══════════════════════════════════════════════════════════════════
// STRIPE CONFIGURATION & LIVE KEY BACKUP
// To switch back to Live Mode, set SecretKey in appsettings.json or use:
// Live Secret Key: "sk_live_grFAhTCLCI2SUkRyV4vdm8fe002XAPbagg"
// ══════════════════════════════════════════════════════════════════

app.MapPost("/api/payment/create-payment-intent", async (PaymentIntentRequest request, IHttpClientFactory httpClientFactory) =>
{
    var machineId = CryptoService.GetProcessorId();

    // 1. Always try the AWS cloud server first so PaymentIntent creation and verification use the exact same Stripe key
    try
    {
        var cloudClient = httpClientFactory.CreateClient();
        var serverUrl = $"{cloudServerBaseUrl}/api/payment/create-payment-intent";
        var reqWithMachine = request with { MachineId = machineId };
        var cloudRes = await cloudClient.PostAsJsonAsync(serverUrl, reqWithMachine);
        var cloudJson = await cloudRes.Content.ReadAsStringAsync();

        if (cloudRes.IsSuccessStatusCode && !string.IsNullOrWhiteSpace(cloudJson))
        {
            paymentCheckoutInitiatedAt = DateTime.UtcNow;
            lastPing = DateTime.UtcNow;
            return Results.Content(cloudJson, "application/json", statusCode: (int)cloudRes.StatusCode);
        }

        // Only fall back to direct Stripe if the cloud server doesn't have the endpoint yet (404)
        if (cloudRes.StatusCode != System.Net.HttpStatusCode.NotFound)
        {
            Console.WriteLine($"[CreatePaymentIntent] Cloud server returned {(int)cloudRes.StatusCode}: {cloudJson}");
            return Results.Content(cloudJson, "application/json", statusCode: (int)cloudRes.StatusCode);
        }
    }
    catch (Exception cloudEx)
    {
        Console.WriteLine($"[CreatePaymentIntent] Cloud server call failed ({cloudEx.Message}), falling back to direct Stripe.");
    }

    var stripeKey = Environment.GetEnvironmentVariable("ANZEE_STRIPE_KEY");
    if (string.IsNullOrWhiteSpace(stripeKey))
    {
        stripeKey = builder.Configuration["Stripe:SecretKey"];
    }
    if (string.IsNullOrWhiteSpace(stripeKey))
    {
        stripeKey = "sk_test_uX9jfd4QJYnMOpADf6mEUMHU00brsi41ZR";
    }

    var publishableKey = builder.Configuration["Stripe:PublishableKey"] ?? "pk_test_pUKPwKfieFQWjBPmX9zS1Lbw00JqTjHhlF";

    long unitAmount = (request.Amount >= 50) ? request.Amount : 1998;

    try
    {
        var stripeClient = httpClientFactory.CreateClient();
        stripeClient.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", stripeKey);

        var formData = new List<KeyValuePair<string, string>>
        {
            new("amount", unitAmount.ToString()),
            new("currency", "usd"),
            new("automatic_payment_methods[enabled]", "true"),
            new("metadata[email]", request.Email?.Trim() ?? ""),
            new("metadata[name]", request.Name?.Trim() ?? "Customer"),
            new("metadata[qty]", (request.Qty > 0 ? request.Qty : 1).ToString()),
            new("metadata[aiEnginesNos]", (request.AiEnginesNos > 0 ? request.AiEnginesNos : 1).ToString()),
            new("metadata[machineId]", machineId ?? "")
        };

        if (!string.IsNullOrWhiteSpace(request.Email))
        {
            formData.Add(new("receipt_email", request.Email.Trim()));
        }

        if (!string.IsNullOrWhiteSpace(request.PostalCode))
        {
            formData.Add(new("metadata[postalCode]", request.PostalCode.Trim()));
        }

        if (!string.IsNullOrWhiteSpace(request.AccountNumber))
        {
            formData.Add(new("metadata[accountNumber]", request.AccountNumber.Trim()));
            formData.Add(new("description", $"Wallet top-up for Customer Account {request.AccountNumber.Trim()}"));
        }

        var formContent = new FormUrlEncodedContent(formData);
        var stripeRes = await stripeClient.PostAsync("https://api.stripe.com/v1/payment_intents", formContent);
        var stripeJson = await stripeRes.Content.ReadAsStringAsync();

        if (!stripeRes.IsSuccessStatusCode)
        {
            return Results.Content(stripeJson, "application/json", statusCode: (int)stripeRes.StatusCode);
        }

        using var doc = System.Text.Json.JsonDocument.Parse(stripeJson);
        var root = doc.RootElement;
        string? clientSecret = root.TryGetProperty("client_secret", out var cs) ? cs.GetString() : null;
        string? id = root.TryGetProperty("id", out var idProp) ? idProp.GetString() : null;

        paymentCheckoutInitiatedAt = DateTime.UtcNow;
        lastPing = DateTime.UtcNow;

        decimal dollars = unitAmount / 100m;
        string formattedAmount = $"USD {dollars:F2}";

        return Results.Ok(new
        {
            clientSecret,
            paymentIntentId = id,
            publishableKey,
            amount = unitAmount,
            amountFormatted = formattedAmount
        });
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { success = false, error = $"Failed to initialize payment: {ex.Message}" });
    }
});

app.MapPost("/api/payment/create-stripe-session", async (StripeSessionRequest request, IHttpClientFactory httpClientFactory) =>
{
    var machineId = CryptoService.GetProcessorId();

    var stripeKey = Environment.GetEnvironmentVariable("ANZEE_STRIPE_KEY");
    if (string.IsNullOrWhiteSpace(stripeKey))
    {
        stripeKey = builder.Configuration["Stripe:SecretKey"];
    }
    if (string.IsNullOrWhiteSpace(stripeKey))
    {
        stripeKey = "sk_test_uX9jfd4QJYnMOpADf6mEUMHU00brsi41ZR";
    }

    async Task<IResult> CreateDirectStripeSessionAsync()
    {
        var stripeClient = httpClientFactory.CreateClient();
        stripeClient.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", stripeKey);

        long unitAmount = (request.Amount >= 50) ? request.Amount : 1998;
        long quantity = (request.Qty > 0) ? request.Qty : 1;

        var successUrl = request.SuccessUrl ?? "http://127.0.0.1:5055/payment-success.html";
        if (!successUrl.Contains("{CHECKOUT_SESSION_ID}"))
        {
            successUrl += (successUrl.Contains("?") ? "&" : "?") + "session_id={CHECKOUT_SESSION_ID}";
        }
        var cancelUrl = request.CancelUrl ?? "http://127.0.0.1:5055/product.html";

        var formData = new List<KeyValuePair<string, string>>
        {
            new("mode", "payment"),
            new("allow_promotion_codes", "true"),
            new("line_items[0][price_data][currency]", "usd"),
            new("line_items[0][price_data][product_data][name]", "Anzee AI Desktop — Lifetime License"),
            new("line_items[0][price_data][product_data][description]", "Machine-locked offline license for Anzee AI Desktop."),
            new("line_items[0][price_data][unit_amount]", unitAmount.ToString()),
            new("line_items[0][quantity]", quantity.ToString()),
            new("success_url", successUrl),
            new("cancel_url", cancelUrl),
            new("metadata[email]", request.Email?.Trim() ?? ""),
            new("metadata[name]", request.Name?.Trim() ?? "Customer"),
            new("metadata[qty]", quantity.ToString()),
            new("metadata[aiEnginesNos]", (request.AiEnginesNos > 0 ? request.AiEnginesNos : 1).ToString()),
            new("metadata[machineId]", machineId ?? "")
        };

        if (!string.IsNullOrWhiteSpace(request.Email))
        {
            formData.Add(new("customer_email", request.Email.Trim()));
        }

        var formContent = new FormUrlEncodedContent(formData);
        var stripeRes = await stripeClient.PostAsync("https://api.stripe.com/v1/checkout/sessions", formContent);
        var stripeJson = await stripeRes.Content.ReadAsStringAsync();

        if (!stripeRes.IsSuccessStatusCode)
        {
            return Results.Content(stripeJson, "application/json", statusCode: (int)stripeRes.StatusCode);
        }

        using var doc = System.Text.Json.JsonDocument.Parse(stripeJson);
        var root = doc.RootElement;
        string? url = root.TryGetProperty("url", out var u) ? u.GetString() : null;
        string? sessionId = root.TryGetProperty("id", out var s) ? s.GetString() : null;

        paymentCheckoutInitiatedAt = DateTime.UtcNow;
        lastPing = DateTime.UtcNow;

        return Results.Ok(new { sessionId, url, checkoutUrl = url });
    }

    // Always route through the AWS cloud server first (works for both Test and Live Stripe modes)
    try
    {
        var client = httpClientFactory.CreateClient();
        var serverUrl = $"{cloudServerBaseUrl}/api/payment/create-stripe-session";
        var reqWithMachine = request with { MachineId = machineId };
        var response = await client.PostAsJsonAsync(serverUrl, reqWithMachine);
        var json = await response.Content.ReadAsStringAsync();

        if (response.IsSuccessStatusCode)
        {
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            var root = doc.RootElement;
            string? url = root.TryGetProperty("url", out var u) ? u.GetString() : null;
            string? checkoutUrl = root.TryGetProperty("checkoutUrl", out var cu) ? cu.GetString() : url;
            string? sessionId = root.TryGetProperty("sessionId", out var s) ? s.GetString() : null;
            if (!string.IsNullOrWhiteSpace(checkoutUrl))
            {
                paymentCheckoutInitiatedAt = DateTime.UtcNow;
                lastPing = DateTime.UtcNow;
                return Results.Ok(new { sessionId, url = url ?? checkoutUrl, checkoutUrl = checkoutUrl ?? url });
            }
        }

        Console.WriteLine($"[CreateStripeSession] Cloud server returned {(int)response.StatusCode}: {json}");
        return await CreateDirectStripeSessionAsync();
    }
    catch (Exception)
    {
        try
        {
            return await CreateDirectStripeSessionAsync();
        }
        catch (Exception directEx)
        {
            return Results.BadRequest(new { success = false, error = $"Payment session creation failed: {directEx.Message}" });
        }
    }
});

app.MapPost("/api/license/resend-key", async (ResendKeyRequest request, IHttpClientFactory httpClientFactory) =>
{
    try
    {
        var client = httpClientFactory.CreateClient();
        var serverUrl = $"{cloudServerBaseUrl}/api/license/resend-key";
        var response = await client.PostAsJsonAsync(serverUrl, request);
        var json = await response.Content.ReadAsStringAsync();
        return Results.Content(json, "application/json", statusCode: (int)response.StatusCode);
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { success = false, error = $"Server connection error: {ex.Message}" });
    }
});

var localOtpStore = new System.Collections.Concurrent.ConcurrentDictionary<string, (string Code, DateTime ExpiresAt, int Attempts, bool Verified)>(StringComparer.OrdinalIgnoreCase);

app.MapPost("/api/license/send-otp", async (SendOtpRequest request, IHttpClientFactory httpClientFactory) =>
{
    if (string.IsNullOrWhiteSpace(request?.Email) || !request.Email.Contains('@'))
        return Results.BadRequest(new { success = false, error = "A valid email address is required." });

    var cleanEmail = request.Email.Trim().ToLowerInvariant();

    // 1. Try cloud server first so cloud SQL DB and cloud Brevo MailKit dispatch the OTP
    try
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var client = httpClientFactory.CreateClient();
        var serverUrl = $"{cloudServerBaseUrl}/api/license/send-otp";
        var response = await client.PostAsJsonAsync(serverUrl, new { email = cleanEmail }, cts.Token);
        var json = await response.Content.ReadAsStringAsync();

        if (response.IsSuccessStatusCode && !string.IsNullOrWhiteSpace(json))
        {
            Console.WriteLine($"[Cloud OTP Proxy] OTP successfully dispatched via cloud server for {cleanEmail}");
            return Results.Content(json, "application/json", statusCode: (int)response.StatusCode);
        }
        else
        {
            Console.WriteLine($"[Cloud OTP Proxy] Cloud send-otp returned {(int)response.StatusCode}: {json}");
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[Cloud OTP Proxy] Cloud send-otp unreachable ({ex.Message}), falling back to local dispatch.");
    }

    // 2. Resilient Local OTP Engine - Generate code instantly (0ms fallback)
    var otpCode = RandomNumberGenerator.GetInt32(100000, 1000000).ToString("D6");
    var expiresAt = DateTime.UtcNow.AddMinutes(30);
    localOtpStore[cleanEmail] = (otpCode, expiresAt, 0, false);

    Console.WriteLine($"==================================================");
    Console.WriteLine($"[ANZEE LOCAL FALLBACK OTP] Target: {cleanEmail} | CODE: {otpCode}");
    Console.WriteLine($"==================================================");

    // 3. Send email asynchronously in background so the UI modal pops up INSTANTLY (< 5ms)
    _ = Task.Run(async () =>
    {
        try
        {
            var smtpHost = Environment.GetEnvironmentVariable("ANZEE_SMTP_HOST") ?? "smtp-relay.brevo.com";
            var smtpUser = Environment.GetEnvironmentVariable("ANZEE_SMTP_USER") ?? "afc73d001@smtp-brevo.com";
            var smtpPass = Environment.GetEnvironmentVariable("ANZEE_SMTP_KEY") ?? "xsmtpsib-6f60ea110631ab9929e6bb50d08f1557b0ad6eaf793d95cc3c369b6b8c298a74-b71bU21wXHKoWO02";
            var smtpFrom = Environment.GetEnvironmentVariable("ANZEE_SMTP_FROM") ?? "maasaws1@gmail.com";

            using var smtp = new System.Net.Mail.SmtpClient(smtpHost, 587)
            {
                Credentials = new System.Net.NetworkCredential(smtpUser, smtpPass),
                EnableSsl = true,
                Timeout = 10000
            };

            var mail = new System.Net.Mail.MailMessage
            {
                From = new System.Net.Mail.MailAddress(smtpFrom, "Anzee"),
                Subject = $"{otpCode} is your Anzee authentication code",
                IsBodyHtml = true
            };
            mail.Headers.Add("X-Auto-Response-Suppress", "All");
            mail.Headers.Add("Auto-Submitted", "auto-generated");

            var plainText = $"Anzee AI Desktop Authentication\n\nPlease use the following authentication code to complete your verification and continue:\n\n{otpCode}\n\nIf you did not initiate this request, you can safely disregard this email.";

            var htmlBody = $@"<!DOCTYPE html>
                                <html lang='en'>
                                <head>
                                  <meta charset='utf-8' />
                                  <meta name='viewport' content='width=device-width, initial-scale=1.0' />
                                  <meta name='format-detection' content='telephone=no, date=no, address=no, email=no' />
                                  <title>Anzee Authentication Code</title>
                                  <style type='text/css'>
                                    body, table, td, p, a, span {{ -webkit-text-size-adjust: 100% !important; -ms-text-size-adjust: 100% !important; }}
                                    table, td {{ mso-table-lspace: 0pt !important; mso-table-rspace: 0pt !important; border-collapse: separate !important; }}
                                    img {{ -ms-interpolation-mode: bicubic !important; }}
                                    a[x-apple-data-detectors], #MessageViewBody a, u + #body a {{
                                      color: inherit !important;
                                      text-decoration: none !important;
                                      font-size: inherit !important;
                                      font-family: inherit !important;
                                      font-weight: inherit !important;
                                      line-height: inherit !important;
                                    }}
                                  </style>
                                </head>
                                <body id='body' style='margin:0 !important; padding:24px 12px !important; background-color:#ffffff !important; font-family:Arial,Helvetica,sans-serif !important;'>
                                  <table role='presentation' cellpadding='0' cellspacing='0' border='0' width='100%' style='margin:0 auto !important; max-width:460px !important;'>
                                    <tr>
                                      <td style='background-color:#ffffff !important; border:1px solid #111111 !important; border-radius:8px !important; padding:24px 28px 32px 28px !important; box-sizing:border-box !important;'>
        
                                        <!-- Logo Top Left -->
                                        <table role='presentation' cellpadding='0' cellspacing='0' border='0' width='100%' style='margin-bottom:22px !important;'>
                                          <tr>
                                            <td align='left' style='padding:0 !important;'>
                                              <img src='https://develop.anzee.net/images/AnzeeLogo.png?ver=2' alt='Anzee' width='88' height='28' border='0' style='display:block !important; height:28px !important; width:auto !important; max-height:28px !important; border:0 !important; outline:none !important; text-decoration:none !important;' />
                                            </td>
                                          </tr>
                                        </table>

                                        <!-- Inner Centered Box -->
                                        <table role='presentation' cellpadding='0' cellspacing='0' border='0' width='100%' style='border-collapse:separate !important;'>
                                          <tr>
                                            <td style='border:1px solid #333333 !important; border-radius:6px !important; background-color:#ffffff !important; padding:24px 20px !important; text-align:center !important;'>
              
                                              <p style='margin:0 0 18px 0 !important; padding:0 !important; font-family:Arial,Helvetica,sans-serif !important; font-size:13px !important; font-weight:600 !important; color:#0056b3 !important; line-height:1.45 !important; text-align:center !important;'>
                                                Copy the 6 digit code and take it to the prompt you came from
                                              </p>

                                              <!-- Code Box -->
                                              <table role='presentation' cellpadding='0' cellspacing='0' border='0' align='center' style='margin:0 auto !important; border-collapse:separate !important;'>
                                                <tr>
                                                  <td align='center' style='border:1px solid #111111 !important; border-radius:4px !important; background-color:#ffffff !important; padding:8px 24px !important; mso-padding-alt:8px 24px !important;'>
                                                    <span style='font-family:Arial,Helvetica,sans-serif !important; font-size:26px !important; font-weight:700 !important; color:#0056b3 !important; letter-spacing:10px !important; padding-left:10px !important; text-decoration:none !important; display:inline-block !important; line-height:1.2 !important; -webkit-text-size-adjust:none !important;'>{otpCode}</span>
                                                  </td>
                                                </tr>
                                              </table>

                                            </td>
                                          </tr>
                                        </table>

                                      </td>
                                    </tr>
                                  </table>
                                </body>
                                </html>";

            mail.Body = htmlBody;
            var plainView = System.Net.Mail.AlternateView.CreateAlternateViewFromString(plainText, null, "text/plain");
            var htmlView = System.Net.Mail.AlternateView.CreateAlternateViewFromString(htmlBody, null, "text/html");
            mail.AlternateViews.Add(plainView);
            mail.AlternateViews.Add(htmlView);
            mail.To.Add(cleanEmail);
            await smtp.SendMailAsync(mail);
            Console.WriteLine($"[ANZEE OTP DISPATCH] Successfully delivered email to {cleanEmail}");
        }
        catch (Exception smtpEx)
        {
            Console.WriteLine($"[Local SMTP Notice] SMTP send failed: {smtpEx.Message}. Dev code is {otpCode}");
        }
    });

    return Results.Ok(new
    {
        success = true,
        message = "Verification code sent to your email address.",
        devOtp = otpCode
    });
});

app.MapPost("/api/license/verify-otp", async (VerifyOtpRequest request, IHttpClientFactory httpClientFactory, ChatDatabase chatDb) =>
{
    if (string.IsNullOrWhiteSpace(request?.Email) || string.IsNullOrWhiteSpace(request?.Otp))
        return Results.BadRequest(new { success = false, verified = false, error = "Email and verification code are required." });

    var cleanEmail = request.Email.Trim().ToLowerInvariant();
    var cleanOtp = request.Otp.Trim();

    // 1. Try cloud server first
    try
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(6));
        var client = httpClientFactory.CreateClient();
        var serverUrl = $"{cloudServerBaseUrl}/api/license/verify-otp";
        var machineId = CryptoService.GetProcessorId();
        var reqWithMachine = request with { MachineId = machineId };
        var response = await client.PostAsJsonAsync(serverUrl, reqWithMachine, cts.Token);
        var json = await response.Content.ReadAsStringAsync();

        if (response.IsSuccessStatusCode && !string.IsNullOrWhiteSpace(json))
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                string? licenseKey = null;
                if (doc.RootElement.TryGetProperty("licenseKey", out var lk1)) licenseKey = lk1.GetString();
                else if (doc.RootElement.TryGetProperty("LicenseKey", out var lk2)) licenseKey = lk2.GetString();

                if (!string.IsNullOrWhiteSpace(licenseKey))
                {
                    var licPath = Path.Combine(AppContext.BaseDirectory, "license.lic");
                    await File.WriteAllTextAsync(licPath, licenseKey);

                    _ = Task.Run(() =>
                    {
                        try
                        {
                            var cfg = LoadConfig();
                            if (!string.IsNullOrWhiteSpace(cfg.ModelPath) && File.Exists(cfg.ModelPath))
                            {
                                var p = engineRunner.GetOrAssignPort(cfg.ModelPath, cfg.Port);
                                engineRunner.StartModel(cfg, cfg.ModelPath, p);
                            }
                        }
                        catch { }
                    });
                }

                // If cloud response doesn't include user object, enrich it from check-email or local SQLite db
                bool hasUser = doc.RootElement.TryGetProperty("user", out var uProp) && uProp.ValueKind == JsonValueKind.Object;
                if (!hasUser)
                {
                    object? userObj = null;
                    bool alreadyPaid = false;

                    try
                    {
                        using var cts2 = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                        var checkUrl = $"{cloudServerBaseUrl}/api/license/check-email?email={Uri.EscapeDataString(cleanEmail)}&machineId={Uri.EscapeDataString(machineId)}";
                        var checkRes = await client.GetAsync(checkUrl, cts2.Token);
                        if (checkRes.IsSuccessStatusCode)
                        {
                            var checkJson = await checkRes.Content.ReadAsStringAsync();
                            using var checkDoc = JsonDocument.Parse(checkJson);
                            if (checkDoc.RootElement.TryGetProperty("alreadyPaidOnMachine", out var ap) && ap.GetBoolean())
                                alreadyPaid = true;
                            if (checkDoc.RootElement.TryGetProperty("user", out var cu) && cu.ValueKind == JsonValueKind.Object)
                                userObj = JsonSerializer.Deserialize<object>(cu.GetRawText());
                        }
                    }
                    catch { }

                    if (userObj == null)
                    {
                        try
                        {
                            using var conn = chatDb.OpenConnection();
                            var localUser = await conn.QueryFirstOrDefaultAsync<dynamic>(
                                @"SELECT CusId, FirstName, LastName, Cname, Email, PostalCode, ContactNum, Country, Street1, Street2, City
                                  FROM LicenseUsers
                                  WHERE LOWER(Email) = @Email
                                  ORDER BY Id DESC
                                  LIMIT 1",
                                new { Email = cleanEmail });

                            if (localUser != null)
                            {
                                string fName = (string?)localUser.FirstName ?? "";
                                string lName = (string?)localUser.LastName ?? "";
                                string cname = (string?)localUser.Cname ?? "";
                                if (string.IsNullOrWhiteSpace(fName) && !string.IsNullOrWhiteSpace(cname))
                                {
                                    var parts = cname.Split(' ');
                                    fName = parts[0];
                                    lName = parts.Length > 1 ? string.Join(" ", parts.Skip(1)) : "";
                                }
                                userObj = new
                                {
                                    cusId = (string?)localUser.CusId,
                                    name = !string.IsNullOrWhiteSpace(cname) ? cname : $"{fName} {lName}".Trim(),
                                    firstName = fName,
                                    lastName = lName,
                                    contactNum = (string?)localUser.ContactNum,
                                    country = (string?)localUser.Country,
                                    postalCode = (string?)localUser.PostalCode,
                                    street1 = (string?)localUser.Street1,
                                    street2 = (string?)localUser.Street2,
                                    city = (string?)localUser.City
                                };
                            }
                        }
                        catch { }
                    }

                    if (userObj != null)
                    {
                        return Results.Ok(new
                        {
                            success = true,
                            verified = true,
                            exists = true,
                            alreadyPaidOnMachine = alreadyPaid,
                            message = "Account found. Existing details loaded.",
                            user = userObj
                        });
                    }
                }
            }
            catch { }

            return Results.Content(json, "application/json", statusCode: (int)response.StatusCode);
        }
        else if (!localOtpStore.ContainsKey(cleanEmail) && !string.IsNullOrWhiteSpace(json))
        {
            // Cloud server responded and we don't have a local OTP fallback, return cloud response directly
            return Results.Content(json, "application/json", statusCode: (int)response.StatusCode);
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[Cloud OTP Proxy] Cloud unreachable ({ex.Message}), verifying locally.");
    }

    // 2. Local Fallback Verification
    if (localOtpStore.TryGetValue(cleanEmail, out var cached))
    {
        if (cached.Attempts >= 5)
        {
            return Results.BadRequest(new { success = false, verified = false, error = "Maximum verification attempts exceeded. Please request a new code." });
        }

        if (DateTime.UtcNow > cached.ExpiresAt)
        {
            return Results.BadRequest(new { success = false, verified = false, error = "Verification code has expired. Please request a new code." });
        }

        if (string.Equals(cleanOtp, cached.Code, StringComparison.Ordinal))
        {
            localOtpStore[cleanEmail] = (cached.Code, cached.ExpiresAt, cached.Attempts, true);

            // Check if user already exists via check-email
            object? userObj = null;
            bool alreadyPaid = false;
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                var client = httpClientFactory.CreateClient();
                var checkUrl = $"{cloudServerBaseUrl}/api/license/check-email?email={Uri.EscapeDataString(cleanEmail)}";
                var checkRes = await client.GetAsync(checkUrl, cts.Token);
                if (checkRes.IsSuccessStatusCode)
                {
                    var checkJson = await checkRes.Content.ReadAsStringAsync();
                    using var doc = JsonDocument.Parse(checkJson);
                    if (doc.RootElement.TryGetProperty("alreadyPaidOnMachine", out var ap) && ap.GetBoolean())
                    {
                        alreadyPaid = true;
                    }
                    if (doc.RootElement.TryGetProperty("user", out var u) && u.ValueKind == JsonValueKind.Object)
                    {
                        userObj = JsonSerializer.Deserialize<object>(u.GetRawText());
                    }
                }
            }
            catch { }

            return Results.Ok(new
            {
                success = true,
                verified = true,
                exists = userObj != null,
                alreadyPaidOnMachine = alreadyPaid,
                message = userObj != null ? "Account found. Existing details loaded." : "Email verified successfully.",
                user = userObj
            });
        }
        else
        {
            localOtpStore[cleanEmail] = (cached.Code, cached.ExpiresAt, cached.Attempts + 1, false);
            return Results.BadRequest(new { success = false, verified = false, error = "Invalid verification code. Please check your email and try again." });
        }
    }

    return Results.BadRequest(new { success = false, verified = false, error = "No active verification code found. Please request a new code." });
});


// ══════════════════════════════════════════════════════════════════
// END LICENSING API ENDPOINTS
// ══════════════════════════════════════════════════════════════════

// ══════════════════════════════════════════════════════════════════
// ORDER FLOW: ID RESERVATION & COMPLETION
// ══════════════════════════════════════════════════════════════════

app.MapPost("/api/order/reserve-ids", async (IHttpClientFactory httpClientFactory) =>
{
    try
    {
        var client = httpClientFactory.CreateClient();
        var serverUrl = $"{cloudServerBaseUrl}/api/order/reserve-ids";
        var response = await client.PostAsync(serverUrl, null);
        var json = await response.Content.ReadAsStringAsync();
        return Results.Content(json, "application/json", statusCode: (int)response.StatusCode);

    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { error = $"Server connection error: {ex.Message}" });
    }
});

// app.MapPost("/api/order/complete", async (OrderCompleteRequest request, IHttpClientFactory httpClientFactory) =>
// {
//     paymentCheckoutInitiatedAt = null;
//     try
//     {
//         var client = httpClientFactory.CreateClient();
//         var serverUrl = $"{cloudServerBaseUrl}/api/order/complete";
//         var response = await client.PostAsJsonAsync(serverUrl, request);
//         var json = await response.Content.ReadAsStringAsync();

//         // Only save locally if the live server accepted the order
//         if (response.IsSuccessStatusCode)
//         {
//             // TODO: create LicenseUser from request
//             // await licenseRepository.InsertUserAsync(user);
//         }


//         return Results.Content(json, "application/json", statusCode: (int)response.StatusCode);

//     }
//     catch (Exception ex)
//     {
//         return Results.BadRequest(new { success = false, error = $"Server connection error: {ex.Message}" });
//     }

// });





app.MapPost("/api/order/complete", async (
    OrderCompleteRequest request,
    IHttpClientFactory httpClientFactory,
    LocalLicenseRepository licenseRepository,
    ChatDatabase chatDb) =>
{
    paymentCheckoutInitiatedAt = null;

    try
    {
        var client = httpClientFactory.CreateClient();

        var serverUrl = $"{cloudServerBaseUrl}/api/order/complete";

        var machineId = CryptoService.GetProcessorId();
        var reqWithMachine = request with { MachineId = machineId };

        var response = await client.PostAsJsonAsync(serverUrl, reqWithMachine);

        var json = await response.Content.ReadAsStringAsync();

        if (response.IsSuccessStatusCode)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                string? licenseKey = null;
                if (doc.RootElement.TryGetProperty("licenseKey", out var lk1)) licenseKey = lk1.GetString();
                else if (doc.RootElement.TryGetProperty("LicenseKey", out var lk2)) licenseKey = lk2.GetString();

                if (!string.IsNullOrWhiteSpace(licenseKey))
                {
                    var licPath = Path.Combine(AppContext.BaseDirectory, "license.lic");
                    await File.WriteAllTextAsync(licPath, licenseKey);

                    _ = Task.Run(() =>
                    {
                        try
                        {
                            var cfg = LoadConfig();
                            if (!string.IsNullOrWhiteSpace(cfg.ModelPath) && File.Exists(cfg.ModelPath))
                            {
                                var p = engineRunner.GetOrAssignPort(cfg.ModelPath, cfg.Port);
                                engineRunner.StartModel(cfg, cfg.ModelPath, p);
                            }
                        }
                        catch { }
                    });
                }
            }
            catch { }

            var synced = await SyncLicenseUserToSqliteAsync(request.Email, chatDb, httpClientFactory, cloudServerBaseUrl);
            if (!synced.Synced)
            {
                var licenseUser = new LicenseUser(
                    Id: 0,
                    CusId: request.TCusId ?? "",
                    FirstName: request.FirstName ?? "",
                    LastName: request.LastName ?? "",
                    Cname: $"{request.FirstName}{request.LastName?.FirstOrDefault()}".Trim(),
                    Email: request.Email,
                    EncryptedProcId: machineId ?? "",
                    UnlockKeyHash: "",
                    IsLicensed: true,
                    PaymentStatus: "Paid",
                    CreatedAt: DateTime.UtcNow,
                    ActivatedAt: DateTime.UtcNow,
                    UnlockKeyCreatedAt: null,
                    PostalCode: request.PostalCode,
                    ContactNum: request.CellPhone,
                    Country: request.AddressCountry,
                    PromoCode: request.PromoCode,
                    OS: request.OperatingSystem,
                    AIEngines: request.AiEnginesNos,
                    Street1: request.StreetLine1,
                    Street2: request.StreetLine2,
                    City: request.City,
                    Quantity: request.QuantityOrdered
                );

                await licenseRepository.InsertUserAsync(licenseUser);
            }
        }
        else
        {
            Console.WriteLine($"[OrderComplete] Cloud server rejected order ({(int)response.StatusCode}): {json}");
        }

        return Results.Content(
            json,
            "application/json",
            statusCode: (int)response.StatusCode
        );
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new
        {
            success = false,
            error = $"Server connection error: {ex.Message}"
        });
    }
});



app.MapGet("/api/license/us-states-tax", async (string us_state, IHttpClientFactory httpClientFactory) =>
{
    try
    {
        var client = httpClientFactory.CreateClient();
        var serverUrl = $"{cloudServerBaseUrl}/api/license/us-states-tax?us_state={Uri.EscapeDataString(us_state ?? "")}";
        var response = await client.GetAsync(serverUrl);
        var json = await response.Content.ReadAsStringAsync();
        return Results.Content(json, "application/json", statusCode: (int)response.StatusCode);
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { available = false, error = $"Server connection error: {ex.Message}" });
    }
});

app.MapGet("/api/license/item", async (int id, IHttpClientFactory httpClientFactory) =>
{
    try
    {
        var client = httpClientFactory.CreateClient();
        var serverUrl = $"{cloudServerBaseUrl}/api/license/item?id={id}";
        var response = await client.GetAsync(serverUrl);
        var json = await response.Content.ReadAsStringAsync();
        return Results.Content(json, "application/json", statusCode: (int)response.StatusCode);
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { available = false, error = $"Server connection error: {ex.Message}" });
    }
});

static async Task<string> GetCurrentLicenseUserEmailAsync(ChatDatabase database)
{
    try
    {
        using var connection = database.OpenConnection();
        var email = (await connection.QueryFirstOrDefaultAsync<string?>(
            @"SELECT Email
              FROM LicenseUsers
              WHERE Email IS NOT NULL AND TRIM(Email) <> ''
              ORDER BY Id DESC
              LIMIT 1"))?.Trim() ?? "";
        if (!string.IsNullOrWhiteSpace(email))
            return email;
    }
    catch { }

    try
    {
        var licPath = Path.Combine(AppContext.BaseDirectory, "license.lic");
        if (File.Exists(licPath))
        {
            var licContent = (await File.ReadAllTextAsync(licPath)).Trim();
            var parts = licContent.Split('|');
            if (parts.Length > 0 && !string.IsNullOrWhiteSpace(parts[0]))
                return parts[0].Trim();
        }
    }
    catch { }

    return "";
}

static string FormatExportDateTime(DateTime? dt)
{
    if (!dt.HasValue) return "";
    var local = dt.Value.Kind == DateTimeKind.Local
        ? dt.Value
        : DateTime.SpecifyKind(dt.Value, DateTimeKind.Utc).ToLocalTime();
    return local.ToString("yyyy MMM dd ddd | hh:mm tt", System.Globalization.CultureInfo.InvariantCulture);
}

static string SyncExportedHtmlHeaderTimes(string htmlContent, DateTime downloadTime)
{
    if (string.IsNullOrWhiteSpace(htmlContent))
        return htmlContent;

    var updatedRemoved = System.Text.RegularExpressions.Regex.Replace(
        htmlContent,
        @"^\s*<div>Updated:[\s\S]*?</div>\r?\n?",
        "",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Multiline);

    var formattedNow = FormatExportDateTime(downloadTime);
    return System.Text.RegularExpressions.Regex.Replace(
        updatedRemoved,
        @"(<div>Created:\s*)([\s\S]*?)(</div>)",
        m => m.Groups[1].Value + formattedNow + m.Groups[3].Value,
        System.Text.RegularExpressions.RegexOptions.IgnoreCase);
}

static string SyncExportedHtmlDateTimes(string htmlContent)
{
    if (string.IsNullOrWhiteSpace(htmlContent))
        return htmlContent;

    return System.Text.RegularExpressions.Regex.Replace(
        htmlContent,
        @"\b(\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}|\d{4} [A-Za-z]{3} \d{2} \d{2}:\d{2}:\d{2})\b",
        m => DateTime.TryParseExact(
            m.Groups[1].Value,
            new[] { "yyyy-MM-dd HH:mm:ss", "yyyy MMM dd HH:mm:ss" },
            System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal,
            out var dt)
            ? FormatExportDateTime(dt)
            : m.Value);
}

static string SyncExportedHtmlTitle(string htmlContent, string newTitle)
{
    if (string.IsNullOrWhiteSpace(htmlContent) || string.IsNullOrWhiteSpace(newTitle))
        return htmlContent;

    var encodedTitle = System.Net.WebUtility.HtmlEncode(newTitle.Trim());
    return System.Text.RegularExpressions.Regex.Replace(
        htmlContent,
        @"(<h1\b[^>]*>)([\s\S]*?)(</h1>)",
        m => $"{m.Groups[1].Value}\n            {encodedTitle}\n        {m.Groups[3].Value}",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase);
}

static string SyncExportedHtmlUserLabel(string htmlContent, string userDisplayName)
{
    if (string.IsNullOrWhiteSpace(htmlContent) || string.IsNullOrWhiteSpace(userDisplayName) || userDisplayName == "USER")
        return htmlContent;

    var encodedUser = System.Net.WebUtility.HtmlEncode(userDisplayName.Trim());
    return System.Text.RegularExpressions.Regex.Replace(
        htmlContent,
        @"(<(?:div|span) class=""meta-text font-semibold[^""]*text-blue-600"">\s*)USER(\s*</(?:div|span)>)",
        m => m.Groups[1].Value + encodedUser + m.Groups[2].Value,
        System.Text.RegularExpressions.RegexOptions.IgnoreCase);
}

static string SyncExportedHtmlQaLabels(string htmlContent)
{
    if (string.IsNullOrWhiteSpace(htmlContent) || htmlContent.Contains("data-qa-badge=\"true\"", StringComparison.OrdinalIgnoreCase))
        return htmlContent;

    int qNum = 0;
    return System.Text.RegularExpressions.Regex.Replace(
        htmlContent,
        @"(<(?:div|span) class=""meta-text font-semibold[^""]*(text-blue-600|text-purple-600)[^""]*"">)([\s\S]*?)(</(?:div|span)>)",
        m =>
        {
            bool isUser = m.Groups[2].Value.Equals("text-blue-600", StringComparison.OrdinalIgnoreCase);
            if (isUser) qNum++;
            var label = isUser ? $"Q{qNum}" : $"A{(qNum == 0 ? 1 : qNum)}";
            var bg = isUser ? "#dbeafe" : "#f3e8ff";
            var color = isUser ? "#2563eb" : "#9333ea";
            return $"<span style=\"display:inline-flex;align-items:center;gap:6px;\"><span data-qa-badge=\"true\" style=\"font-weight:700;font-size:11px;padding:1px 6px;border-radius:4px;background:{bg};color:{color};\">{label}</span>{m.Value}</span>";
        },
        System.Text.RegularExpressions.RegexOptions.IgnoreCase);
}

static List<string> GetChromiumBrowserCandidates()
{
    var progFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
    var progFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    return new List<string>
    {
        Path.Combine(progFilesX86, @"Microsoft\Edge\Application\msedge.exe"),
        Path.Combine(progFiles, @"Microsoft\Edge\Application\msedge.exe"),
        Path.Combine(localAppData, @"Microsoft\Edge\Application\msedge.exe"),
        Path.Combine(progFiles, @"Google\Chrome\Application\chrome.exe"),
        Path.Combine(progFilesX86, @"Google\Chrome\Application\chrome.exe"),
        Path.Combine(localAppData, @"Google\Chrome\Application\chrome.exe"),
        Path.Combine(progFiles, @"BraveSoftware\Brave-Browser\Application\brave.exe"),
        Path.Combine(localAppData, @"BraveSoftware\Brave-Browser\Application\brave.exe")
    };
}

static async Task<byte[]?> ConvertHtmlToPdfAsync(string htmlContent)
{
    var tempDir = Path.Combine(Path.GetTempPath(), "AnzeePdfExport_" + Guid.NewGuid().ToString("N"));
    var profileDir = Path.Combine(tempDir, "profile");
    Directory.CreateDirectory(profileDir);
    var htmlPath = Path.Combine(tempDir, "export.html");
    var pdfPath = Path.Combine(tempDir, "export.pdf");

    try
    {
        await File.WriteAllTextAsync(htmlPath, htmlContent, Encoding.UTF8);
        var htmlUri = new Uri(htmlPath).AbsoluteUri;
        var args = $"--headless=new --disable-gpu --no-pdf-header-footer --user-data-dir=\"{profileDir}\" --print-to-pdf=\"{pdfPath}\" \"{htmlUri}\"";

        foreach (var browserPath in GetChromiumBrowserCandidates())
        {
            if (!File.Exists(browserPath)) continue;
            try
            {
                using var proc = Process.Start(new ProcessStartInfo
                {
                    FileName = browserPath,
                    Arguments = args,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true
                });
                if (proc != null)
                {
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(25));
                    await proc.WaitForExitAsync(cts.Token);
                    if (File.Exists(pdfPath) && new FileInfo(pdfPath).Length > 0)
                        return await File.ReadAllBytesAsync(pdfPath);
                }
            }
            catch { }
        }
    }
    finally
    {
        try { Directory.Delete(tempDir, recursive: true); } catch { }
    }

    return null;
}

static async Task<List<VaultChatMessageDto>> GetVaultItemMessagesAsync(
    DataBankItem item,
    ChatRepository chatRepository,
    string? userNameOverride)
{
    var result = new List<VaultChatMessageDto>();
    var userLabel = !string.IsNullOrWhiteSpace(userNameOverride) ? userNameOverride.Trim() : "USER";

    int sessionId = 0;
    var match = System.Text.RegularExpressions.Regex.Match(
        item.MyRef ?? "",
        @"Exported session (\d+)",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    if (match.Success && int.TryParse(match.Groups[1].Value, out var parsedId))
    {
        sessionId = parsedId;
    }

    if (sessionId > 0)
    {
        var conv = await chatRepository.GetConversation(sessionId);
        if (conv.Count > 0)
        {
            int idx = 0;
            int qNum = 0;
            foreach (var message in conv)
            {
                if (!string.IsNullOrWhiteSpace(message.Question))
                {
                    qNum++;
                    result.Add(new VaultChatMessageDto(
                        idx++,
                        "user",
                        userLabel,
                        FormatExportDateTime(message.Timestamp),
                        StripHtmlTags(message.Question),
                        $"Q{qNum}"));
                }

                var ansLabel = $"A{(qNum == 0 ? 1 : qNum)}";
                if (message.Responses != null && message.Responses.Any())
                {
                    foreach (var resp in message.Responses)
                    {
                        var modelLabel = !string.IsNullOrWhiteSpace(resp.Model) ? resp.Model : "AI Assistant";
                        result.Add(new VaultChatMessageDto(
                            idx++,
                            "assistant",
                            $"AI Assistant ({modelLabel})",
                            FormatExportDateTime(resp.CreatedAt ?? message.Timestamp),
                            resp.Answer ?? "",
                            ansLabel));
                    }
                }
                else if (!string.IsNullOrWhiteSpace(message.Answer))
                {
                    var modelLabel = !string.IsNullOrWhiteSpace(message.Model) ? message.Model : "AI Assistant";
                    result.Add(new VaultChatMessageDto(
                        idx++,
                        "assistant",
                        $"AI Assistant ({modelLabel})",
                        FormatExportDateTime(message.AnswerTimestamp ?? message.Timestamp),
                        message.Answer,
                        ansLabel));
                }
            }
            return result;
        }
    }

    if (!string.IsNullOrWhiteSpace(item.Path) && File.Exists(item.Path))
    {
        var html = await File.ReadAllTextAsync(item.Path);
        html = SyncExportedHtmlDateTimes(html);
        var bubbleMatches = System.Text.RegularExpressions.Regex.Matches(
            html,
            @"<div class=""(user-bubble|ai-bubble)"">([\s\S]*?)</div>\s*(?=<div class=""(?:user-bubble|ai-bubble)""|<script|</div>\s*</body>|$)",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        int idx = 0;
        int qNum = 0;
        foreach (System.Text.RegularExpressions.Match bm in bubbleMatches)
        {
            var isUser = bm.Groups[1].Value.Equals("user-bubble", StringComparison.OrdinalIgnoreCase);
            if (isUser) qNum++;
            var qaLabel = isUser ? $"Q{qNum}" : $"A{(qNum == 0 ? 1 : qNum)}";
            var inner = bm.Groups[2].Value;

            var senderMatch = System.Text.RegularExpressions.Regex.Match(
                inner,
                @"<(?:div|span) class=""meta-text font-semibold[^""]*"">([\s\S]*?)</(?:div|span)>",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            var rawSender = senderMatch.Success
                ? System.Net.WebUtility.HtmlDecode(senderMatch.Groups[1].Value.Trim())
                : (isUser ? userLabel : "AI Assistant");
            if (isUser && rawSender == "USER") rawSender = userLabel;

            var tsMatch = System.Text.RegularExpressions.Regex.Match(
                inner,
                @"<(?:div|span) class=""(?:timestamp|meta-text) text-xs[^""]*"">([\s\S]*?)</(?:div|span)>",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            var ts = tsMatch.Success ? System.Net.WebUtility.HtmlDecode(tsMatch.Groups[1].Value.Trim()) : "";

            var bodyMatch = System.Text.RegularExpressions.Regex.Match(
                inner,
                @"<div class=""text-slate-800[^""]*"">([\s\S]*?)</div>",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            var body = bodyMatch.Success
                ? System.Net.WebUtility.HtmlDecode(StripHtmlTags(bodyMatch.Groups[1].Value)).Trim()
                : "";

            result.Add(new VaultChatMessageDto(idx++, isUser ? "user" : "assistant", rawSender, ts, body, qaLabel));
        }
    }

    return result;
}

static string BuildHtmlForSelectedMessages(string title, List<VaultChatMessageDto> messages)
{
    var html = new StringBuilder();
    html.AppendLine("""
<!DOCTYPE html>
<html lang="en">
<head>
    <meta charset="UTF-8">
    <meta name="viewport" content="width=device-width, initial-scale=1.0">
    <title>Chat Export</title>
    <script src="https://cdn.tailwindcss.com"></script>
    <style>
        body { font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, sans-serif; background-color: #f8fafc; }
        .chat-container { max-width: 900px; margin: 0 auto; padding: 30px 20px; }
        .chat-header { border-bottom: 2px solid #e2e8f0; padding-bottom: 16px; margin-bottom: 24px; }
        .user-bubble { background-color: #f8fafc; border: 1px solid #e2e8f0; border-radius: 12px; padding: 16px; margin-bottom: 20px; }
        .ai-bubble { background-color: #ffffff; border: 1px solid #e2e8f0; border-radius: 12px; padding: 16px; margin-bottom: 20px; box-shadow: 0 1px 3px rgba(0,0,0,0.05); }
        .meta-text { font-size: 12px; color: #64748b; }
    </style>
</head>
<body>
    <div class="chat-container">
""");

    html.AppendLine($"""
        <div class="chat-header">
            <h1 class="text-2xl font-bold text-slate-800">{HtmlEncode(title)}</h1>
            <div class="text-sm text-slate-600 mt-3">
                <div>Created: {FormatExportDateTime(DateTime.Now)}</div>
            </div>
        </div>
""");

    foreach (var msg in messages)
    {
        var isUser = msg.Role == "user";
        var bubbleClass = isUser ? "user-bubble" : "ai-bubble";
        var senderColor = isUser ? "text-blue-600" : "text-purple-600";
        var badgeBg = isUser ? "#dbeafe" : "#f3e8ff";
        var badgeColor = isUser ? "#2563eb" : "#9333ea";
        var bodyClass = isUser ? "text-slate-800 text-lg" : "text-slate-800 text-sm whitespace-pre-wrap";

        html.AppendLine($"""
        <div class="{bubbleClass}">
            <div style="display:flex;align-items:center;justify-content:space-between;gap:12px;margin-bottom:4px;">
                <span style="display:inline-flex;align-items:center;gap:6px;">
                    <span data-qa-badge="true" style="font-weight:700;font-size:11px;padding:1px 6px;border-radius:4px;background:{badgeBg};color:{badgeColor};">{HtmlEncode(msg.QaLabel)}</span>
                    <span class="meta-text font-semibold {senderColor}">{HtmlEncode(msg.SenderLabel)}</span>
                </span>
                <span class="meta-text text-xs">{HtmlEncode(msg.Timestamp)}</span>
            </div>
            <div class="{bodyClass}">{HtmlEncode(msg.Content)}</div>
        </div>
""");
    }

    html.AppendLine("""
    </div>
</body>
</html>
""");
    return html.ToString();
}

static async Task<(bool Synced, string? RefID, string? CusId, string FirstName, string LastName, string Cname)> SyncLicenseUserToSqliteAsync(
    string email,
    ChatDatabase database,
    IHttpClientFactory httpClientFactory,
    string cloudServerBaseUrl)
{
    var cleanEmail = (email ?? string.Empty).Trim();
    if (string.IsNullOrWhiteSpace(cleanEmail))
        return (false, null, null, "", "", "");

    var client = httpClientFactory.CreateClient();
    var candidateBaseUrls = new List<string>();
    if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ANZEE_CLOUD_URL")))
    {
        candidateBaseUrls.Add("http://127.0.0.1:5005");
    }
    if (!candidateBaseUrls.Contains(cloudServerBaseUrl, StringComparer.OrdinalIgnoreCase))
    {
        candidateBaseUrls.Add(cloudServerBaseUrl);
    }

    foreach (var baseUrl in candidateBaseUrls)
    {
        var url = $"{baseUrl.TrimEnd('/')}/api/license/user-record?email={Uri.EscapeDataString(cleanEmail)}";
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var res = await client.GetAsync(url, cts.Token);
            if (res.StatusCode == System.Net.HttpStatusCode.NotFound && baseUrl != candidateBaseUrls[^1])
                continue;

            if (!res.IsSuccessStatusCode)
                continue;

            var json = await res.Content.ReadAsStringAsync(cts.Token);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("record", out var r) || r.ValueKind != JsonValueKind.Object)
                continue;

            static string? Str(JsonElement el, string prop) =>
                el.TryGetProperty(prop, out var v) && v.ValueKind != JsonValueKind.Null && v.ValueKind != JsonValueKind.Undefined
                    ? v.ToString()
                    : null;

            static int? IntVal(JsonElement el, string prop)
            {
                if (!el.TryGetProperty(prop, out var v) || v.ValueKind == JsonValueKind.Null || v.ValueKind == JsonValueKind.Undefined)
                    return null;
                if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n)) return n;
                return int.TryParse(v.ToString(), out var parsed) ? parsed : null;
            }

            static int BoolInt(JsonElement el, string prop)
            {
                if (!el.TryGetProperty(prop, out var v) || v.ValueKind == JsonValueKind.Null || v.ValueKind == JsonValueKind.Undefined)
                    return 0;
                if (v.ValueKind == JsonValueKind.True) return 1;
                if (v.ValueKind == JsonValueKind.False) return 0;
                if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n)) return n != 0 ? 1 : 0;
                return bool.TryParse(v.ToString(), out var b) && b ? 1 : 0;
            }

            var refId = Str(r, "refID");
            var cusId = Str(r, "cusId");
            var name = (Str(r, "name") ?? "").Trim();
            var recEmail = (Str(r, "email") ?? cleanEmail).Trim();
            var encryptedProcId = Str(r, "encryptedProcId");
            var unlockKey = Str(r, "unlockKey");
            var isLicensed = BoolInt(r, "isLicensed");
            var paymentStatus = Str(r, "paymentStatus");
            var createdAt = Str(r, "createdAt");
            var activatedAt = Str(r, "activatedAt");
            var postalCode = Str(r, "postalCode");
            var contactNum = Str(r, "contactNum");
            var state = Str(r, "state");
            var country = Str(r, "country");
            var promoCode = Str(r, "promoCode");
            var os = Str(r, "os");
            var aiEngines = IntVal(r, "aiEngines");
            var quantity = IntVal(r, "quantity");
            var street1 = Str(r, "street1");
            var street2 = Str(r, "street2");
            var city = Str(r, "city");
            var unlockKeyCreatedAt = Str(r, "unlockKeyCreatedAt");
            var product = Str(r, "product");
            var productVersion = Str(r, "productVersion");
            var emailVerified = IntVal(r, "emailVerified");

            string fName = "";
            string lName = "";
            if (!string.IsNullOrWhiteSpace(name))
            {
                var nParts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                fName = nParts[0];
                lName = nParts.Length > 1 ? string.Join(" ", nParts.Skip(1)) : "";
            }
            string cname = !string.IsNullOrWhiteSpace(fName)
                ? $"{fName}{lName.FirstOrDefault()}".Trim()
                : name;

            var paramObj = new
            {
                RefID = refId,
                CusId = cusId,
                Name = name,
                FirstName = fName,
                LastName = lName,
                Cname = cname,
                Email = recEmail,
                EncryptedProcId = encryptedProcId,
                UnlockKey = unlockKey,
                IsLicensed = isLicensed,
                PaymentStatus = paymentStatus,
                CreatedAt = createdAt,
                ActivatedAt = activatedAt,
                PostalCode = postalCode,
                ContactNum = contactNum,
                State = state,
                Country = country,
                PromoCode = promoCode,
                OS = os,
                AIEngines = aiEngines,
                Quantity = quantity,
                Street1 = street1,
                Street2 = street2,
                City = city,
                UnlockKeyCreatedAt = unlockKeyCreatedAt,
                Product = product,
                ProductVersion = productVersion,
                EmailVerified = emailVerified
            };

            using var conn = database.OpenConnection();
            var existingId = await conn.QueryFirstOrDefaultAsync<int?>(
                "SELECT Id FROM LicenseUsers WHERE LOWER(Email) = LOWER(@Email) ORDER BY Id DESC LIMIT 1",
                new { Email = recEmail });

            if (existingId.HasValue)
            {
                await conn.ExecuteAsync(
                    @"UPDATE LicenseUsers SET
                        RefID = @RefID,
                        CusId = @CusId,
                        Name = @Name,
                        FirstName = @FirstName,
                        LastName = @LastName,
                        Cname = @Cname,
                        Email = @Email,
                        EncryptedProcId = @EncryptedProcId,
                        UnlockKey = @UnlockKey,
                        IsLicensed = @IsLicensed,
                        PaymentStatus = @PaymentStatus,
                        CreatedAt = @CreatedAt,
                        ActivatedAt = @ActivatedAt,
                        PostalCode = @PostalCode,
                        ContactNum = @ContactNum,
                        State = @State,
                        Country = @Country,
                        PromoCode = @PromoCode,
                        OS = @OS,
                        AIEngines = @AIEngines,
                        Quantity = @Quantity,
                        Street1 = @Street1,
                        Street2 = @Street2,
                        City = @City,
                        UnlockKeyCreatedAt = @UnlockKeyCreatedAt,
                        Product = @Product,
                        ProductVersion = @ProductVersion,
                        EmailVerified = @EmailVerified
                      WHERE Id = @Id;",
                    new
                    {
                        Id = existingId.Value,
                        paramObj.RefID,
                        paramObj.CusId,
                        paramObj.Name,
                        paramObj.FirstName,
                        paramObj.LastName,
                        paramObj.Cname,
                        paramObj.Email,
                        paramObj.EncryptedProcId,
                        paramObj.UnlockKey,
                        paramObj.IsLicensed,
                        paramObj.PaymentStatus,
                        paramObj.CreatedAt,
                        paramObj.ActivatedAt,
                        paramObj.PostalCode,
                        paramObj.ContactNum,
                        paramObj.State,
                        paramObj.Country,
                        paramObj.PromoCode,
                        paramObj.OS,
                        paramObj.AIEngines,
                        paramObj.Quantity,
                        paramObj.Street1,
                        paramObj.Street2,
                        paramObj.City,
                        paramObj.UnlockKeyCreatedAt,
                        paramObj.Product,
                        paramObj.ProductVersion,
                        paramObj.EmailVerified
                    });
            }
            else
            {
                await conn.ExecuteAsync(
                    @"INSERT INTO LicenseUsers (
                        RefID, CusId, Name, FirstName, LastName, Cname, Email,
                        EncryptedProcId, UnlockKey, IsLicensed, PaymentStatus,
                        CreatedAt, ActivatedAt, PostalCode, ContactNum, State, Country,
                        PromoCode, OS, AIEngines, Quantity, Street1, Street2, City,
                        UnlockKeyCreatedAt, Product, ProductVersion, EmailVerified
                      ) VALUES (
                        @RefID, @CusId, @Name, @FirstName, @LastName, @Cname, @Email,
                        @EncryptedProcId, @UnlockKey, @IsLicensed, @PaymentStatus,
                        @CreatedAt, @ActivatedAt, @PostalCode, @ContactNum, @State, @Country,
                        @PromoCode, @OS, @AIEngines, @Quantity, @Street1, @Street2, @City,
                        @UnlockKeyCreatedAt, @Product, @ProductVersion, @EmailVerified
                      );",
                    paramObj);
            }

            return (true, refId, cusId, fName, lName, cname);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[SyncLicenseUser] Failed via {url}: {ex.Message}");
        }
    }

    return (false, null, null, "", "", "");
}

app.MapGet("/api/open-support", async (ChatDatabase database, IHttpClientFactory httpClientFactory) =>
{
    try
    {
        string? refId = null;
        string? cusId = null;
        string? email = null;

        using (var conn = database.OpenConnection())
        {
            var row = await conn.QueryFirstOrDefaultAsync<dynamic>(
                @"SELECT RefID, CusId, Email
                  FROM LicenseUsers
                  ORDER BY Id DESC
                  LIMIT 1");

            if (row != null)
            {
                refId = row.RefID as string;
                cusId = row.CusId as string;
                email = row.Email as string;
            }
        }

        if (string.IsNullOrWhiteSpace(refId) && string.IsNullOrWhiteSpace(cusId))
        {
            var lookupEmail = !string.IsNullOrWhiteSpace(email)
                ? email!
                : await GetCurrentLicenseUserEmailAsync(database);

            if (!string.IsNullOrWhiteSpace(lookupEmail))
            {
                var synced = await SyncLicenseUserToSqliteAsync(lookupEmail, database, httpClientFactory, cloudServerBaseUrl);
                if (synced.Synced)
                {
                    refId = synced.RefID;
                    cusId = synced.CusId;
                }
            }
        }

        var memberId = !string.IsNullOrWhiteSpace(refId) ? refId.Trim() : (cusId ?? "").Trim();
        var baseUrl = Environment.GetEnvironmentVariable("ANZEE_ASK_US_URL");
        if (string.IsNullOrWhiteSpace(baseUrl))
            baseUrl = builder.Configuration["AskUsUrl"];
        if (string.IsNullOrWhiteSpace(baseUrl))
            baseUrl = "https://develop.anzee.net/AskUs.html";

        var separator = baseUrl.Contains('?') ? "&" : "?";
        var targetUrl = $"{baseUrl}{separator}r=1&m={Uri.EscapeDataString(memberId)}";

        Process.Start(new ProcessStartInfo
        {
            FileName = targetUrl,
            UseShellExecute = true
        });
        return Results.Ok(new { success = true, url = targetUrl, memberId });
    }
    catch (Exception ex)
    {
        return Results.BadRequest(new { success = false, error = $"Failed to open support portal: {ex.Message}" });
    }
});

app.MapGet("/api/customer-accounts/current", async (string? accountNumber, ChatDatabase database, IHttpClientFactory httpClientFactory) =>
{
    string currentEmail = await GetCurrentLicenseUserEmailAsync(database);

    object? prefillObj = null;
    try
    {
        using var conn = database.OpenConnection();
        var lu = await conn.QueryFirstOrDefaultAsync<dynamic>(
            @"SELECT Name, Email, ContactNum, Street1, Street2, City, State, PostalCode, Country
              FROM LicenseUsers
              ORDER BY Id DESC
              LIMIT 1");

        if (lu != null)
        {
            string luName = (lu.Name as string ?? "").Trim();
            string luEmail = (lu.Email as string ?? "").Trim();
            string luPhone = (lu.ContactNum as string ?? "").Trim();
            string luStreet1 = (lu.Street1 as string ?? "").Trim();
            string luStreet2 = (lu.Street2 as string ?? "").Trim();
            string luCity = (lu.City as string ?? "").Trim();
            string luState = (lu.State as string ?? "").Trim();
            string luPostalCode = (lu.PostalCode as string ?? "").Trim();
            string luCountry = (lu.Country as string ?? "").Trim();
            var addrParts = new[]
            {
                luStreet1,
                luStreet2,
                luCity,
                luState,
                luPostalCode,
                luCountry
            }.Where(s => !string.IsNullOrWhiteSpace(s));

            prefillObj = new
            {
                customerName = luName,
                companyName = luName,
                email = !string.IsNullOrWhiteSpace(luEmail) ? luEmail : currentEmail,
                phone = luPhone,
                region = luCountry,
                country = luCountry,
                postalCode = luPostalCode,
                state = luState,
                city = luCity,
                street1 = luStreet1,
                street2 = luStreet2,
                address = string.Join(", ", addrParts)
            };
        }
    }
    catch { }

    if (prefillObj == null && !string.IsNullOrWhiteSpace(currentEmail))
    {
        prefillObj = new
        {
            customerName = "",
            companyName = "",
            email = currentEmail,
            phone = "",
            region = "",
            address = ""
        };
    }

    var client = httpClientFactory.CreateClient();
    var candidateBaseUrls = new List<string>();
    if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ANZEE_CLOUD_URL")))
    {
        candidateBaseUrls.Add("http://127.0.0.1:5005");
    }
    if (!candidateBaseUrls.Contains(cloudServerBaseUrl, StringComparer.OrdinalIgnoreCase))
    {
        candidateBaseUrls.Add(cloudServerBaseUrl);
    }

    var query = $"?email={Uri.EscapeDataString(currentEmail)}&accountNumber={Uri.EscapeDataString(accountNumber ?? "")}";
    int lastStatusCode = 502;
    string? lastError = null;

    foreach (var baseUrl in candidateBaseUrls)
    {
        var serverUrl = $"{baseUrl.TrimEnd('/')}/api/customer-accounts/current{query}";
        try
        {
            var response = await client.GetAsync(serverUrl);
            var json = await response.Content.ReadAsStringAsync();
            lastStatusCode = (int)response.StatusCode;

            if (response.StatusCode == System.Net.HttpStatusCode.NotFound && baseUrl != candidateBaseUrls[^1])
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(json))
            {
                if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                {
                    return Results.Json(
                        new { success = false, error = $"Backend endpoint not found at {serverUrl} (HTTP 404).", prefill = prefillObj },
                        statusCode: 404);
                }
                return Results.StatusCode(lastStatusCode);
            }

            if (response.IsSuccessStatusCode && prefillObj != null)
            {
                try
                {
                    using var doc = JsonDocument.Parse(json);
                    var dict = JsonSerializer.Deserialize<Dictionary<string, object?>>(json) ?? new();
                    dict["prefill"] = prefillObj;
                    return Results.Ok(dict);
                }
                catch { }
            }

            return Results.Content(json, "application/json", statusCode: lastStatusCode);
        }
        catch (Exception ex)
        {
            lastError = ex.Message;
        }
    }

    return Results.Json(
        new { success = false, error = $"Server connection error: {lastError ?? $"HTTP {lastStatusCode}"}", prefill = prefillObj },
        statusCode: lastStatusCode == 404 ? 404 : 502);
});

app.MapPost("/api/customer-accounts/wallet/topup", async (WalletTopUpRequest request, IHttpClientFactory httpClientFactory) =>
{
    var client = httpClientFactory.CreateClient();
    var candidateBaseUrls = new List<string>();
    if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ANZEE_CLOUD_URL")))
    {
        candidateBaseUrls.Add("http://127.0.0.1:5005");
    }
    if (!candidateBaseUrls.Contains(cloudServerBaseUrl, StringComparer.OrdinalIgnoreCase))
    {
        candidateBaseUrls.Add(cloudServerBaseUrl);
    }

    int lastStatusCode = 502;
    string? lastError = null;
    foreach (var baseUrl in candidateBaseUrls)
    {
        var serverUrl = $"{baseUrl.TrimEnd('/')}/api/customer-accounts/wallet/topup";
        try
        {
            var response = await client.PostAsJsonAsync(serverUrl, request);
            var json = await response.Content.ReadAsStringAsync();
            lastStatusCode = (int)response.StatusCode;

            if (response.StatusCode == System.Net.HttpStatusCode.NotFound && baseUrl != candidateBaseUrls[^1])
                continue;

            if (string.IsNullOrWhiteSpace(json))
                return Results.StatusCode(lastStatusCode);

            return Results.Content(json, "application/json", statusCode: lastStatusCode);
        }
        catch (Exception ex)
        {
            lastError = ex.Message;
        }
    }

    return Results.Json(
        new { success = false, error = $"Server connection error: {lastError ?? $"HTTP {lastStatusCode}"}" },
        statusCode: lastStatusCode == 404 ? 404 : 502);
});

app.MapGet("/api/customer-accounts/{accountNumber}/wallet/transactions", async (string accountNumber, IHttpClientFactory httpClientFactory) =>
{
    var client = httpClientFactory.CreateClient();
    var candidateBaseUrls = new List<string>();
    if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ANZEE_CLOUD_URL")))
    {
        candidateBaseUrls.Add("http://127.0.0.1:5005");
    }
    if (!candidateBaseUrls.Contains(cloudServerBaseUrl, StringComparer.OrdinalIgnoreCase))
    {
        candidateBaseUrls.Add(cloudServerBaseUrl);
    }

    int lastStatusCode = 502;
    string? lastError = null;
    foreach (var baseUrl in candidateBaseUrls)
    {
        var serverUrl = $"{baseUrl.TrimEnd('/')}/api/customer-accounts/{Uri.EscapeDataString(accountNumber)}/wallet/transactions";
        try
        {
            var response = await client.GetAsync(serverUrl);
            var json = await response.Content.ReadAsStringAsync();
            lastStatusCode = (int)response.StatusCode;

            if (response.StatusCode == System.Net.HttpStatusCode.NotFound && baseUrl != candidateBaseUrls[^1])
                continue;

            if (string.IsNullOrWhiteSpace(json))
                return Results.StatusCode(lastStatusCode);

            return Results.Content(json, "application/json", statusCode: lastStatusCode);
        }
        catch (Exception ex)
        {
            lastError = ex.Message;
        }
    }

    return Results.Json(
        new { success = false, error = $"Server connection error: {lastError ?? $"HTTP {lastStatusCode}"}" },
        statusCode: lastStatusCode == 404 ? 404 : 502);
});

app.MapPost("/api/customer-accounts", async (CustomerAccountRequest request, ChatDatabase database, IHttpClientFactory httpClientFactory) =>
{
    var ownerEmail = string.IsNullOrWhiteSpace(request.OwnerEmail)
        ? await GetCurrentLicenseUserEmailAsync(database)
        : request.OwnerEmail.Trim();
    var enrichedRequest = request with { OwnerEmail = ownerEmail };

    var client = httpClientFactory.CreateClient();
    var candidateBaseUrls = new List<string>();
    if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ANZEE_CLOUD_URL")))
    {
        candidateBaseUrls.Add("http://127.0.0.1:5005");
    }
    if (!candidateBaseUrls.Contains(cloudServerBaseUrl, StringComparer.OrdinalIgnoreCase))
    {
        candidateBaseUrls.Add(cloudServerBaseUrl);
    }

    string lastServerUrl = $"{cloudServerBaseUrl}/api/customer-accounts";
    int lastStatusCode = 502;
    string? lastError = null;

    foreach (var baseUrl in candidateBaseUrls)
    {
        var serverUrl = $"{baseUrl.TrimEnd('/')}/api/customer-accounts";
        lastServerUrl = serverUrl;
        try
        {
            var response = await client.PostAsJsonAsync(serverUrl, enrichedRequest);
            var json = await response.Content.ReadAsStringAsync();
            lastStatusCode = (int)response.StatusCode;

            if (response.StatusCode == System.Net.HttpStatusCode.NotFound && baseUrl != candidateBaseUrls[^1])
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(json))
            {
                if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                {
                    return Results.Json(
                        new { success = false, error = $"Backend endpoint not found at {serverUrl} (HTTP 404). Deploy AnzeeBackendAPI with CustomerAccountsController or run it locally on port 5005." },
                        statusCode: 404);
                }
                return Results.StatusCode(lastStatusCode);
            }

            return Results.Content(json, "application/json", statusCode: lastStatusCode);
        }
        catch (Exception ex)
        {
            lastError = ex.Message;
        }
    }

    return Results.Json(
        new { success = false, error = $"Server connection error ({lastServerUrl}): {lastError ?? $"HTTP {lastStatusCode}"}" },
        statusCode: lastStatusCode == 404 ? 404 : 502);
});


app.MapGet("/api/license/current-user", async (ChatDatabase database, IHttpClientFactory httpClientFactory) =>
{
    try
    {
        using var connection = database.OpenConnection();

        var user = await connection.QueryFirstOrDefaultAsync<CurrentUserDto>(
            @"SELECT FirstName, LastName, Cname
              FROM LicenseUsers
              ORDER BY Id DESC
              LIMIT 1");

        if (user != null && !string.IsNullOrWhiteSpace(user.Cname))
        {
            var formattedCname = user.Cname;
            if (!string.IsNullOrWhiteSpace(user.FirstName) && !string.IsNullOrWhiteSpace(user.LastName))
            {
                formattedCname = $"{user.FirstName.Trim()}{user.LastName.Trim().FirstOrDefault()}";
            }
            else if (!string.IsNullOrWhiteSpace(formattedCname))
            {
                var parts = formattedCname.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 2 && parts[1].Length == 1)
                {
                    formattedCname = $"{parts[0]}{parts[1]}";
                }
            }

            if (formattedCname != user.Cname)
            {
                try
                {
                    await connection.ExecuteAsync(
                        "UPDATE LicenseUsers SET Cname = @Cname WHERE Cname = @OldCname",
                        new { Cname = formattedCname, OldCname = user.Cname });
                }
                catch { }
            }

            return Results.Ok(new
            {
                firstName = user.FirstName,
                lastName = user.LastName,
                cname = formattedCname
            });
        }

        // ── Self-healing: If SQLite LicenseUsers has no user, sync from license.lic + cloud ──
        var licPath = Path.Combine(AppContext.BaseDirectory, "license.lic");
        if (File.Exists(licPath))
        {
            var licContent = (await File.ReadAllTextAsync(licPath)).Trim();
            var parts = licContent.Split('|');
            if (parts.Length > 0 && !string.IsNullOrWhiteSpace(parts[0]))
            {
                var email = parts[0].Trim();
                try
                {
                    var synced = await SyncLicenseUserToSqliteAsync(email, database, httpClientFactory, cloudServerBaseUrl);
                    if (synced.Synced)
                    {
                        return Results.Ok(new
                        {
                            firstName = synced.FirstName,
                            lastName = synced.LastName,
                            cname = synced.Cname
                        });
                    }
                }
                catch (Exception syncEx)
                {
                    Console.WriteLine($"[CurrentUser Sync] Failed to sync user from cloud: {syncEx.Message}");
                }
            }
        }

        if (user == null)
        {
            return Results.NotFound(new
            {
                success = false,
                message = "No user found in LicenseUsers."
            });
        }

        var finalCname = user.Cname ?? "";
        if (!string.IsNullOrWhiteSpace(user.FirstName) && !string.IsNullOrWhiteSpace(user.LastName))
        {
            finalCname = $"{user.FirstName.Trim()}{user.LastName.Trim().FirstOrDefault()}";
        }
        else if (finalCname.Contains(' '))
        {
            var parts = finalCname.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 && parts[1].Length == 1)
            {
                finalCname = $"{parts[0]}{parts[1]}";
            }
        }

        return Results.Ok(new
        {
            firstName = user.FirstName,
            lastName = user.LastName,
            cname = finalCname
        });
    }
    catch (Exception ex)
    {
        return Results.Problem(
            $"Failed to load current user: {ex.Message}");
    }
});



app.MapPost("/api/title", async (TitleRequest request, TitleGeneratorService service) =>
{
    var title = await service.GenerateTitle(request.Text);
    return Results.Ok(new TitleResponse(title));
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

    LaunchDesktopApp(startUrl);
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
        // Check if license is valid before starting the engine
        var licenseService = app.Services.GetRequiredService<LicenseService>();
        var licResult = licenseService.CheckLicense();

        if (!licResult.IsValid)
        {
            Console.WriteLine($"Engine auto-start skipped: {licResult.Reason}");
            return;
        }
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

if (enableIdleShutdown)
{
    _ = Task.Run(async () =>
    {
        while (true)
        {
            await Task.Delay(15000);

            // 60-second grace period at startup to allow the browser to launch and establish connection
            if (DateTime.UtcNow - startupTime < TimeSpan.FromSeconds(60))
            {
                continue;
            }

            var now = DateTime.UtcNow;

            // Clean up genuinely stale tabs using staleTabTimeout (5 min), not 15s (which triggers on Chrome background throttling)
            foreach (var pair in activeTabs)
            {
                if (now - pair.Value > staleTabTimeout)
                {
                    activeTabs.TryRemove(pair.Key, out _);
                    Console.WriteLine($"Watchdog removed stale tab: {pair.Key}");
                }
            }

            // Only exit if idle beyond configured idleTimeout and no downloads/payments are active
            if (activeTabs.IsEmpty && (now - lastPing > idleTimeout) && (now - lastActivity > idleTimeout))
            {
                bool isPaymentPending = paymentCheckoutInitiatedAt.HasValue &&
                    (DateTime.UtcNow - paymentCheckoutInitiatedAt.Value) < TimeSpan.FromMinutes(30);
                bool hasActiveDownload = activeModelDownloads.Values.Any(d =>
                    string.Equals(d.Status, "downloading", StringComparison.OrdinalIgnoreCase));

                if (!isPaymentPending && !hasActiveDownload)
                {
                    Console.WriteLine("Idle timeout reached with no active browser tabs. Stopping engines and exiting application...");
                    try { engineRunner.Stop(); } catch { }
                    try { titleRunner.Stop(); } catch { }
                    Environment.Exit(0);
                }
            }
        }
    });
}

app.MapControllers();


app.Run("http://127.0.0.1:5055");




EngineConfig LoadConfig()
{
    var contentRoot = AppContext.BaseDirectory;
    var modelsDir = ResolveModelsDirectory(contentRoot, startupWorkingDirectory);
    var settingsFile = Path.Combine(contentRoot, "engine-settings.json");

    if (!File.Exists(settingsFile))
    {
        var projectDir = Directory.GetParent(modelsDir)?.FullName;
        if (!string.IsNullOrEmpty(projectDir))
        {
            var projectSettings = Path.Combine(projectDir, "engine-settings.json");
            if (File.Exists(projectSettings))
            {
                settingsFile = projectSettings;
            }
        }
    }

    EngineConfig config;
    if (!File.Exists(settingsFile))
    {
        config = EngineConfig.Default;
    }
    else
    {
        try
        {
            var json = File.ReadAllText(settingsFile);
            config = JsonSerializer.Deserialize<EngineConfig>(json, JsonOptions.Default) ?? EngineConfig.Default;
        }
        catch
        {
            config = EngineConfig.Default;
        }
    }

    // Resolve modelPath to a verified file
    string? resolvedModelPath = null;

    // 1. Check if config.ModelPath is already valid
    if (!string.IsNullOrWhiteSpace(config.ModelPath) && File.Exists(config.ModelPath))
    {
        resolvedModelPath = config.ModelPath;
    }
    // 2. Check if filename exists inside any Models directory
    else if (!string.IsNullOrWhiteSpace(config.ModelPath))
    {
        var fileName = Path.GetFileName(config.ModelPath);
        foreach (var dir in GetAllModelDirectories(modelsDir))
        {
            var localPath = Path.Combine(dir, fileName);
            if (File.Exists(localPath))
            {
                resolvedModelPath = localPath;
                break;
            }
        }
    }

    // 3. Fallback: discover first .gguf in Models directory
    if (string.IsNullOrWhiteSpace(resolvedModelPath))
    {
        foreach (var dir in GetAllModelDirectories(modelsDir))
        {
            var candidate = Directory.EnumerateFiles(dir, "*.gguf", SearchOption.AllDirectories)
                .FirstOrDefault(f => !Path.GetFileName(f).Contains("mmproj", StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrWhiteSpace(candidate))
            {
                resolvedModelPath = candidate;
                break;
            }
        }
    }

    if (!string.IsNullOrWhiteSpace(resolvedModelPath))
    {
        config = config with { ModelPath = resolvedModelPath };
    }

    return config;
}

static string ResolveModelsDirectory(string baseDir, string? workingDir = null)
{
    // 1. If baseDir/Models exists and contains any .gguf files, use it
    var localModels = Path.Combine(baseDir, "Models");
    if (Directory.Exists(localModels) && Directory.EnumerateFiles(localModels, "*.gguf", SearchOption.AllDirectories).Any())
    {
        return localModels;
    }

    // 2. Check initial working directory if provided and different
    if (!string.IsNullOrWhiteSpace(workingDir))
    {
        var workDirModels = Path.Combine(workingDir, "Models");
        if (Directory.Exists(workDirModels) && Directory.EnumerateFiles(workDirModels, "*.gguf", SearchOption.AllDirectories).Any())
        {
            return workDirModels;
        }
    }

    // 3. Walk up the directory tree to find project root containing Models with .gguf or .csproj
    try
    {
        var dir = new DirectoryInfo(baseDir);
        while (dir != null && dir.Parent != null)
        {
            dir = dir.Parent;
            var candidate = Path.Combine(dir.FullName, "Models");
            if (Directory.Exists(candidate) && Directory.EnumerateFiles(candidate, "*.gguf", SearchOption.AllDirectories).Any())
            {
                return candidate;
            }
            if (File.Exists(Path.Combine(dir.FullName, "LocalPrivateAIChat.csproj")) && Directory.Exists(candidate))
            {
                return candidate;
            }
        }
    }
    catch
    {
    }

    // 4. If workingDir Models exists (even if empty, e.g. for downloads)
    if (!string.IsNullOrWhiteSpace(workingDir))
    {
        var workDirModels = Path.Combine(workingDir, "Models");
        if (Directory.Exists(workDirModels))
        {
            return workDirModels;
        }
    }

    // Fallback: localModels
    return localModels;
}

static IEnumerable<string> GetAllModelDirectories(string primaryModelsDirectory)
{
    var dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    if (!string.IsNullOrWhiteSpace(primaryModelsDirectory) && Directory.Exists(primaryModelsDirectory))
    {
        dirs.Add(primaryModelsDirectory);
    }
    var baseModels = Path.Combine(AppContext.BaseDirectory, "Models");
    if (Directory.Exists(baseModels))
    {
        dirs.Add(baseModels);
    }
    return dirs;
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

static void LaunchDesktopApp(string url)
{
    if (OperatingSystem.IsWindows())
    {
        var candidates = GetChromiumBrowserCandidates();

        const string disableWritingAssistFlags = "--disable-features=msEdgeCompose,msEdgeWritingAssistance,msEdgeEditor,Compose,WritingAssistance";
        var appLaunchArgs = $"--app=\"{url}\" --window-size=1500,920 {disableWritingAssistFlags}";

        foreach (var browserPath in candidates)
        {
            if (File.Exists(browserPath))
            {
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = browserPath,
                        Arguments = appLaunchArgs,
                        UseShellExecute = true
                    });
                    return;
                }
                catch
                {
                    // Fall through to next browser candidate
                }
            }
        }

        // Try launching msedge.exe or chrome.exe via Windows shell App Paths
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "msedge.exe",
                Arguments = appLaunchArgs,
                UseShellExecute = true
            });
            return;
        }
        catch { }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "chrome.exe",
                Arguments = appLaunchArgs,
                UseShellExecute = true
            });
            return;
        }
        catch { }
    }

    // Fallback: standard system default browser launch
    try
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = url,
            UseShellExecute = true
        });
    }
    catch
    {
        if (OperatingSystem.IsWindows())
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd",
                Arguments = $"/c start {url}",
                CreateNoWindow = true
            });
        }
    }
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


        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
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
                client.Timeout = TimeSpan.FromMilliseconds(150);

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
            client.Timeout = TimeSpan.FromMilliseconds(500);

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

            runningByModel[requestedModel] = new RunningEngine(
                null,
                port,
                modelPath,
                "Attached to existing server",
                -1
            );

            Console.WriteLine($"Attached to existing server on port {port}");
            return true;
        }
        catch
        {
            return false;
        }
    }

    public bool IsModelRunning(string modelPath)
    {
        lock (syncRoot)
        {
            var key = Path.GetFileName(modelPath);
            return runningByModel.TryGetValue(key, out var existing) &&
                   (existing.Process == null || !existing.Process.HasExited);
        }
    }

    public void RestartIfRunningWithDifferentGpuLayers(EngineConfig config, string modelPath)
    {
        lock (syncRoot)
        {
            var key = Path.GetFileName(modelPath);
            if (runningByModel.TryGetValue(key, out var existing) &&
                (existing.Process == null || !existing.Process.HasExited) &&
                (existing.GpuLayers != config.GpuLayers || existing.ContextSize != config.ContextSize))
            {
                var port = existing.Port;
                StopModel(modelPath);
                StartModel(config, modelPath, port);
            }
        }
    }

    public EngineStartResult StartModel(EngineConfig config, string modelPath, int port)
    {
        lock (syncRoot)
        {
            Console.WriteLine($"START MODEL: {Path.GetFileName(modelPath)} (gpuLayers={config.GpuLayers}, ctx={config.ContextSize})");
            var key = Path.GetFileName(modelPath);
            var modeChanged = false;

            if (runningByModel.TryGetValue(key, out var existing) &&
                (existing.Process == null || !existing.Process.HasExited))
            {
                if (existing.GpuLayers == config.GpuLayers &&
                    (existing.ContextSize == 0 || existing.ContextSize == config.ContextSize))
                {
                    return new EngineStartResult(true, "Model already loaded.", JustStarted: false);
                }

                Console.WriteLine($"Switching {key} hardware mode (gpuLayers {existing.GpuLayers} -> {config.GpuLayers}, ctx {existing.ContextSize} -> {config.ContextSize}). Restarting model...");
                try
                {
                    if (existing.Process is { HasExited: false })
                    {
                        existing.Process.Kill(entireProcessTree: true);
                        existing.Process.WaitForExit(3000);
                    }
                }
                catch { }
                finally
                {
                    existing.Process?.Dispose();
                    runningByModel.Remove(key);
                }
                modeChanged = true;
            }

            if (runningByModel.TryGetValue(key, out var stale))
            {
                stale.Process?.Dispose();
                runningByModel.Remove(key);
            }

            if (!modeChanged)
            {
                var existingPort = FindRunningModelPort(modelPath);
                if (existingPort.HasValue)
                {
                    Console.WriteLine($"REATTACHED {Path.GetFileName(modelPath)} ON PORT {existingPort.Value}");
                    runningByModel[key] = new RunningEngine(
                        null,
                        existingPort.Value,
                        modelPath,
                        "Attached to existing server",
                        config.GpuLayers
                    );

                    portByModel[key] = existingPort.Value;

                    return new EngineStartResult(
                        true,
                        $"Attached to existing server on port {existingPort.Value}",
                        false
                    );
                }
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

            var mmproj = FindMmproj(modelPath);
            if (!string.IsNullOrWhiteSpace(mmproj))
            {
                Console.WriteLine("Vision model detected");
                Console.WriteLine($"MMProj : {mmproj}");
            }

            List<string> BuildArgs(int ctxSize, int gpuLayers, bool quantKv)
            {
                var args = new List<string>
                {
                    "--model", Quote(modelPath),
                    "--host", "127.0.0.1",
                    "--port", port.ToString(),
                    "--ctx-size", ctxSize.ToString(),
                    "--n-gpu-layers", gpuLayers.ToString(),
                    "--parallel", "1"
                };
                if (quantKv && gpuLayers > 0)
                {
                    args.Add("--cache-type-k");
                    args.Add("q8_0");
                    args.Add("--cache-type-v");
                    args.Add("q8_0");
                }
                if (!string.IsNullOrWhiteSpace(mmproj))
                {
                    args.Add("--mmproj");
                    args.Add(Quote(mmproj));
                }
                return args;
            }

            Process? LaunchProcess(string engineDirLocal, List<string> args)
            {
                try
                {
                    File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "engine.log"), $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] Starting engine: {enginePath} {string.Join(' ', args)}{Environment.NewLine}");
                }
                catch { }

                var si = new ProcessStartInfo
                {
                    FileName = enginePath,
                    Arguments = string.Join(' ', args),
                    WorkingDirectory = engineDirLocal,
                    UseShellExecute = false,
                    RedirectStandardError = true,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true
                };
                si.EnvironmentVariables["PATH"] = engineDirLocal + ";" + Environment.GetEnvironmentVariable("PATH");

                var proc = Process.Start(si);
                if (proc is not null)
                {
                    proc.OutputDataReceived += (_, a) => AppendLog(key, a.Data);
                    proc.ErrorDataReceived += (_, a) => AppendLog(key, a.Data);
                    proc.BeginOutputReadLine();
                    proc.BeginErrorReadLine();
                }
                return proc;
            }

            var engineDir = Path.GetDirectoryName(enginePath) ?? AppContext.BaseDirectory;
            var initialCtx = config.ContextSize > 0 ? config.ContextSize : 8192;
            var process = LaunchProcess(engineDir, BuildArgs(initialCtx, config.GpuLayers, quantKv: config.GpuLayers > 0));
            if (process is null)
            {
                return new EngineStartResult(false, "Could not start the local engine process.", JustStarted: false);
            }

            if (process.WaitForExit(1200) && process.ExitCode != 0)
            {
                var exitCode = process.ExitCode;
                process.Dispose();

                // Fallback 1: if GPU mode crashed with larger ctx, retry on GPU with ctx 8192 / 4096
                if (config.GpuLayers > 0 && initialCtx > 4096)
                {
                    int retryCtx = initialCtx > 8192 ? 8192 : 4096;
                    Console.WriteLine($"Llama-server exited ({exitCode}) on GPU (ctx={initialCtx}). Retrying on GPU with ctx {retryCtx}...");
                    var gpuRetry = LaunchProcess(engineDir, BuildArgs(retryCtx, config.GpuLayers, quantKv: true));
                    if (gpuRetry != null && !(gpuRetry.WaitForExit(1200) && gpuRetry.ExitCode != 0))
                    {
                        runningByModel[key] = new RunningEngine(gpuRetry, port, key, "", config.GpuLayers, retryCtx);
                        return new EngineStartResult(true, $"Local engine started on GPU with context size {retryCtx}.", JustStarted: true);
                    }
                    gpuRetry?.Dispose();
                }

                // Fallback 2: if GPU still couldn't allocate, cleanly fall back to CPU (RAM)
                if (config.GpuLayers > 0)
                {
                    int cpuCtx = Math.Min(initialCtx, 8192);
                    Console.WriteLine($"Llama-server could not run on GPU (layers={config.GpuLayers}). Falling back to CPU (RAM, ctx={cpuCtx})...");
                    var cpuRetry = LaunchProcess(engineDir, BuildArgs(cpuCtx, 0, quantKv: false));
                    if (cpuRetry != null && !(cpuRetry.WaitForExit(1200) && cpuRetry.ExitCode != 0))
                    {
                        runningByModel[key] = new RunningEngine(cpuRetry, port, key, "", 0, cpuCtx);
                        return new EngineStartResult(true, "Local engine automatically fell back to CPU (RAM).", JustStarted: true);
                    }
                    cpuRetry?.Dispose();
                }

                // Fallback 3: CPU with minimal context 4096
                if (initialCtx > 4096)
                {
                    Console.WriteLine($"Retrying on CPU with fallback context size 4096...");
                    var minCpuRetry = LaunchProcess(engineDir, BuildArgs(4096, 0, quantKv: false));
                    if (minCpuRetry != null && !(minCpuRetry.WaitForExit(1200) && minCpuRetry.ExitCode != 0))
                    {
                        runningByModel[key] = new RunningEngine(minCpuRetry, port, key, "", 0, 4096);
                        return new EngineStartResult(true, "Local engine started on CPU with fallback context size 4096.", JustStarted: true);
                    }
                    minCpuRetry?.Dispose();
                }

                return new EngineStartResult(false, $"Local engine crashed during startup with exit code {exitCode}.", JustStarted: false);
            }

            runningByModel[key] = new RunningEngine(
                process,
                port,
                key,
                "",
                config.GpuLayers,
                initialCtx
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
                try
                {
                    if (engine.Process is { HasExited: false })
                    {
                        engine.Process.Kill(entireProcessTree: true);
                        engine.Process.WaitForExit(2000);
                    }
                }
                catch { }

                try { engine.Process?.Dispose(); } catch { }
            }

            runningByModel.Clear();
            portByModel.Clear();
        }

        // Also terminate any reattached or orphaned llama-server.exe processes belonging to this application
        try
        {
            var baseDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            foreach (var proc in Process.GetProcessesByName("llama-server"))
            {
                try
                {
                    bool shouldKill = false;
                    try
                    {
                        var procPath = proc.MainModule?.FileName;
                        if (string.IsNullOrWhiteSpace(procPath) ||
                            procPath.StartsWith(baseDir, StringComparison.OrdinalIgnoreCase) ||
                            procPath.EndsWith(Path.Combine("engine", "llama-server.exe"), StringComparison.OrdinalIgnoreCase))
                        {
                            shouldKill = true;
                        }
                    }
                    catch
                    {
                        // If MainModule is inaccessible, still stop our engine process
                        shouldKill = true;
                    }

                    if (shouldKill && !proc.HasExited)
                    {
                        proc.Kill(entireProcessTree: true);
                        proc.WaitForExit(1500);
                    }
                }
                catch { }
                finally
                {
                    try { proc.Dispose(); } catch { }
                }
            }
        }
        catch { }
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

        try
        {
            File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "engine.log"), $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{key}] {line}{Environment.NewLine}");
        }
        catch { }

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
    string LastLog,
    int GpuLayers = 0,
    int ContextSize = 0
);

public sealed record AutoSelectHardwareRequest(
    string ModelPath,
    long? SizeBytes = null,
    bool ApplyConfig = true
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
public sealed record ModelInfo(string Name, string Path, long Size, bool SupportsVision, DateTime ModifiedUtc);
public sealed record ModelDownloadRequest(string Url, string FileName);
public sealed record ModelDownloadCancelRequest(string FileName);
public sealed class ModelDownloadProgress
{
    public string FileName { get; set; } = "";
    public long DownloadedBytes { get; set; }
    public long TotalBytes { get; set; }
    public int Percent { get; set; }
    public string Status { get; set; } = "idle";
    public string? Error { get; set; }
}
public sealed record ChatRequest(ChatMessage[] Messages, double Temperature = 0.7, string ModelPath = "", int SessionId = 0, int[]? ImageIds = null, bool StoreKnowledge = true, bool UseKnowledgeContext = true);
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
public record ActivationServerResponse(bool Success, string? LicenseKey, string? Error, string? Redirect);
public record ResendKeyRequest(string Email);
public sealed record CustomerAccountRequest(
    string? CustomerName,
    string? CompanyName,
    string? Email,
    string? Phone,
    string? AccountType,
    string? Industry,
    string? Region,
    string? Country,
    string? PostalCode,
    string? State,
    string? Street1,
    string? Street2,
    string? City,
    string? Address,
    string? Notes,
    string? OwnerEmail = null
);

public sealed record WalletTopUpRequest(
    string? AccountNumber,
    decimal Amount,
    string? Currency,
    string? StripePaymentIntentId,
    string? Description
);
public record CurrentUserDto(
    string? FirstName,
    string? LastName,
    string? Cname
);

internal static class WindowManager
{
    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr OpenDesktop(string lpszDesktop, uint dwFlags, bool fInherit, uint dwDesiredAccess);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool EnumDesktopWindows(IntPtr hDesktop, EnumWindowsProc lpfn, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool CloseDesktop(IntPtr hDesktop);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

    private const uint WM_CLOSE = 0x0010;
    private const uint WM_SYSCOMMAND = 0x0112;
    private static readonly IntPtr SC_CLOSE = (IntPtr)0xF060;

    public static void CloseApplicationWindows(string? targetToken = null, string? targetTitle = null)
    {
        if (!OperatingSystem.IsWindows()) return;

        try
        {
            var matchedHandles = new HashSet<IntPtr>();

            bool EvaluateWindow(IntPtr hWnd)
            {
                var sb = new StringBuilder(512);
                int len = GetWindowText(hWnd, sb, 512);
                if (len > 0)
                {
                    string windowTitle = sb.ToString();

                    var classSb = new StringBuilder(256);
                    GetClassName(hWnd, classSb, 256);
                    string className = classSb.ToString();

                    // Skip developer IDEs or database tools
                    if (windowTitle.Contains("Visual Studio", StringComparison.OrdinalIgnoreCase) ||
                        windowTitle.Contains("Antigravity", StringComparison.OrdinalIgnoreCase) ||
                        windowTitle.Contains("SQL Server", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }

                    bool isTarget = false;

                    if (!string.IsNullOrEmpty(targetToken) && windowTitle.Contains(targetToken, StringComparison.OrdinalIgnoreCase))
                    {
                        isTarget = true;
                    }
                    else if (windowTitle.Contains("AnzeeAppClosing", StringComparison.OrdinalIgnoreCase))
                    {
                        isTarget = true;
                    }
                    else if (!string.IsNullOrEmpty(targetTitle) && windowTitle.Equals(targetTitle, StringComparison.OrdinalIgnoreCase))
                    {
                        isTarget = true;
                    }
                    else if ((windowTitle.StartsWith("Anzee Private AI", StringComparison.OrdinalIgnoreCase) ||
                              windowTitle.StartsWith("Anzee AI Desktop", StringComparison.OrdinalIgnoreCase) ||
                              windowTitle.StartsWith("Anzee Desktop", StringComparison.OrdinalIgnoreCase)) &&
                             !windowTitle.Contains("Google Chrome", StringComparison.OrdinalIgnoreCase) &&
                             !windowTitle.Contains("Microsoft​ Edge", StringComparison.OrdinalIgnoreCase) &&
                             !windowTitle.Contains("Microsoft Edge", StringComparison.OrdinalIgnoreCase))
                    {
                        isTarget = true;
                    }
                    else if (windowTitle.Equals("about:blank", StringComparison.OrdinalIgnoreCase) && className == "Chrome_WidgetWin_1")
                    {
                        isTarget = true;
                    }

                    if (isTarget)
                    {
                        matchedHandles.Add(hWnd);
                    }
                }
                return true;
            }

            // Enumerate windows on current desktop
            EnumWindows((hWnd, lParam) => EvaluateWindow(hWnd), IntPtr.Zero);

            // Also enumerate Default desktop in case the process runs in a different window station/desktop
            try
            {
                IntPtr hDesktop = OpenDesktop("Default", 0, false, 0x0100 /* DESKTOP_READOBJECTS */);
                if (hDesktop != IntPtr.Zero)
                {
                    EnumDesktopWindows(hDesktop, (hWnd, lParam) => EvaluateWindow(hWnd), IntPtr.Zero);
                    CloseDesktop(hDesktop);
                }
            }
            catch { }

            foreach (var hWnd in matchedHandles)
            {
                Console.WriteLine($"Posting close messages to application window (HWND: {hWnd})");
                PostMessage(hWnd, WM_SYSCOMMAND, SC_CLOSE, IntPtr.Zero);
                PostMessage(hWnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error closing application windows: {ex.Message}");
        }
    }
}

record VaultChatMessageDto(int Index, string Role, string SenderLabel, string Timestamp, string Content, string QaLabel);
record VaultPdfSelectionRequest(int[]? Indices, string? UserName);
