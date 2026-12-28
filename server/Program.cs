using AnzeeBackendAPI.Controllers;

var builder = WebApplication.CreateBuilder(args);

// Configure Kestrel port (default 5005, or from PORT / ASPNETCORE_URLS env vars)
var port = Environment.GetEnvironmentVariable("PORT") ?? "5005";
var url = Environment.GetEnvironmentVariable("ASPNETCORE_URLS") ?? $"http://0.0.0.0:{port}";
builder.WebHost.UseUrls(url);

// Add controllers with JSON options
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.PropertyNameCaseInsensitive = true;
    });

// CORS: allow requests from local desktop apps and browsers
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader();
    });
});

// Rate limiting: prevent brute-force, DoS, and SMTP spam (60 requests/minute per IP)
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.GlobalLimiter = System.Threading.RateLimiting.PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
    {
        var forwardHeader = httpContext.Request.Headers["X-Forwarded-For"].FirstOrDefault();
        var clientIp = !string.IsNullOrWhiteSpace(forwardHeader)
            ? forwardHeader.Split(',')[0].Trim()
            : httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: clientIp,
            factory: _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions
            {
                AutoReplenishment = true,
                PermitLimit = 60,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            });
    });
});

var app = builder.Build();

// Security Headers Middleware
app.Use(async (context, next) =>
{
    context.Response.Headers.Append("X-Content-Type-Options", "nosniff");
    context.Response.Headers.Append("X-Frame-Options", "DENY");
    context.Response.Headers.Append("X-XSS-Protection", "1; mode=block");
    context.Response.Headers.Append("Referrer-Policy", "strict-origin-when-cross-origin");
    await next();
});

app.UseRouting();

app.UseCors("AllowAll");

app.UseRateLimiter();

// Auto-initialize DB tables on startup (safeguarded)
try
{
    await LicenseController.EnsureTablesExistAsync();
}
catch (Exception ex)
{
    Console.WriteLine($"[Startup Warning] Could not auto-initialize DB tables: {ex.Message}");
}

app.MapControllers();

// Health check and root diagnostic endpoints
app.MapGet("/", () => Results.Ok(new
{
    service = "AnzeeBackendAPI",
    status = "running",
    version = "1.0.0",
    time = DateTime.UtcNow
}));

app.MapGet("/api/health", () => Results.Ok(new
{
    status = "healthy",
    time = DateTime.UtcNow
}));

app.Run();
