# Anzee Private AI (Local AI Hub) — Comprehensive Technical Documentation

**Tailored for Chancellor & Gallaha Law Company**

This document provides a comprehensive technical guide to the **Anzee Private AI** platform. It details the system architecture, stack rationales, schema definitions, cryptographic mechanisms, and every logical permutation of the startup, registration, and payment workflows—complete with core code snippets and explanations.

---

## 1. Executive Summary & Privacy Architecture

**Anzee Private AI** is a fully offline, self-contained, and privacy-first local chat assistant customized for **Chancellor & Gallaha Law Company**.

In legal environments, confidentiality is paramount. Standard cloud AI models (such as OpenAI's GPT or Anthropic's Claude) present compliance and privacy challenges because sensitive client data leaves the local network. This application eliminates those concerns by executing open-source large language models (LLMs) entirely on the user's local hardware without requiring an internet connection.

### Core Privacy Guarantees:

- **Zero Cloud Leakage**: No chat data, system inputs, or history is ever sent to external servers.
- **Hardware Bound (Offline Check)**: The registration validates the license locally against physical hardware IDs (WMI Processor ID) without needing to query a remote validation API during normal use.
- **Loopback Enforcement**: All internal network traffic is bound strictly to `127.0.0.1`.

---

## 2. Technology Stack & Rationale

- **Backend Runtime & Hosting**: **.NET 8 (C#)** using **ASP.NET Core Minimal APIs**.
  - _Rationale_: .NET 8 provides exceptional execution speed, low memory footprints, and native compilation options for Windows binaries (`WinExe`). Minimal APIs keep the backend lightweight and responsive, acting as a supervisor for the inference engine.
- **Database micro-ORM**: **Dapper** over **Microsoft.Data.SqlClient** connecting to **Microsoft SQL Server**.
  - _Rationale_: Dapper is a fast, lightweight micro-ORM that allows writing raw, highly-optimized SQL queries with parameterization, avoiding Entity Framework Core migration overhead.
- **Local Inference Engine**: **`llama.cpp` Windows binaries** (`llama-server.exe` running GGUF models).
  - _Rationale_: High-performance local inference utilizing `.gguf` quantized formats (e.g. Llama 3.2, Qwen, Phi) which runs efficiently on consumer-grade legal workstations.
- **Frontend Layer**: **HTML5, Vanilla JS (ES6), CSS3**, and **Tailwind CSS** (via CDN).
  - _Rationale_: Highly portable, loads instantly, and streams word tokens via **Server-Sent Events (SSE)**.
- **Security & Cryptography**: **AES-256 (CBC Mode)** and **SHA-256**.
  - _Rationale_: AES-256 CBC encrypts the CPU Processor ID to generate the local license file (`license.lic`). SHA-256 hashes the activation key prior to storing it in the SQL database, preventing plaintext leakage.

---

## 3. Project Directory Map

- **Entry Point & APIs**: [Program.cs](file:///d:/Projects/AI-Hub/Program.cs)
- **Configuration Files**: [appsettings.json](file:///d:/Projects/AI-Hub/appsettings.json) & [engine-settings.json](file:///d:/Projects/AI-Hub/engine-settings.json)
- **Cryptographic Logic**: [CryptoService.cs](file:///d:/Projects/AI-Hub/Services/CryptoService.cs)
- **Database Operations**: [DatabaseService.cs](file:///d:/Projects/AI-Hub/Services/DatabaseService.cs)
- **License Gate Logic**: [LicenseService.cs](file:///d:/Projects/AI-Hub/Services/LicenseService.cs)
- **Static Assets**:
  - Main Chat Page: [index.html](file:///d:/Projects/AI-Hub/wwwroot/index.html) & [chat-new.js](file:///d:/Projects/AI-Hub/wwwroot/chat-new.js)
  - Registration: [register.html](file:///d:/Projects/AI-Hub/wwwroot/register.html) & [register.js](file:///d:/Projects/AI-Hub/wwwroot/register.js)
  - Payment Setup: [payment.html](file:///d:/Projects/AI-Hub/wwwroot/payment.html) & [payment.js](file:///d:/Projects/AI-Hub/wwwroot/payment.js)
  - Activation Gate: [activate.html](file:///d:/Projects/AI-Hub/wwwroot/activate.html) & [activate.js](file:///d:/Projects/AI-Hub/wwwroot/activate.js)
  - Custom Styling: [styles.css](file:///d:/Projects/AI-Hub/wwwroot/styles.css)
- **Database SQL Scripts**: [license_schema.sql](file:///d:/Projects/AI-Hub/license_schema.sql) & [license_sample_data.sql](file:///d:/Projects/AI-Hub/license_sample_data.sql)

---

## 4. Database Schema & C# Models

Licensing registration and transaction states are managed via two tables: `LicenseUsers` and `Payments`.

### 4.1 SQL Schema Definitions

```sql
CREATE TABLE LicenseUsers (
    Id              INT                 IDENTITY(1,1) PRIMARY KEY,
    Name            NVARCHAR(150)       NOT NULL,
    Email           NVARCHAR(256)       NOT NULL,
    EncryptedProcId NVARCHAR(MAX)       NOT NULL, -- AES-256 ciphertext of WMI CPU ID
    UnlockKey       NVARCHAR(64)        NOT NULL, -- SHA-256 hash of the activation key
    IsLicensed      BIT                 NOT NULL DEFAULT 0,
    PaymentStatus   NVARCHAR(50)        NOT NULL DEFAULT 'Pending', -- 'Pending', 'Paid', 'Comped'
    CreatedAt       DATETIME            NOT NULL DEFAULT GETUTCDATE(),
    ActivatedAt     DATETIME            NULL,
    OptEmail        NVARCHAR(100)       NULL,
    ContactNum      NVARCHAR(50)        NOT NULL,
    OptContactNum   NVARCHAR(50)        NULL
);

CREATE TABLE Payments (
    Id             INT             IDENTITY(1,1) PRIMARY KEY,
    UserId         INT             NOT NULL FOREIGN KEY REFERENCES LicenseUsers(Id),
    Amount         DECIMAL(18,2)   NOT NULL,
    Currency       NVARCHAR(10)    NOT NULL,
    CardHolderName NVARCHAR(150)   NULL,
    CardLast4      NVARCHAR(4)     NULL,
    Status         NVARCHAR(50)    NOT NULL DEFAULT 'Pending', -- 'Pending', 'Success', 'Failed'
    AttemptedAt    DATETIME        NOT NULL DEFAULT GETUTCDATE(),
    CompletedAt    DATETIME        NULL
);
```

### 4.2 C# Records ([LicenseModels.cs](file:///d:/Projects/AI-Hub/Models/LicenseModels.cs))

The records bind directly to Dapper query mappings:

```csharp
public record LicenseUser(
    int Id,
    string Name,
    string Email,
    string EncryptedProcId,
    string UnlockKeyHash,       // SHA-256 hex of the plain unlock key
    bool IsLicensed,
    string PaymentStatus,
    DateTime CreatedAt,
    DateTime? ActivatedAt,
    string? OptEmail,
    string ContactNum,
    string? OptContactNum
);

public record Payment(
    int Id,
    int UserId,
    decimal Amount,
    string Currency,
    string? CardHolderName,
    string? CardLast4,
    string Status,
    DateTime AttemptedAt,
    DateTime? CompletedAt
);
```

---

## 5. Licensing & Cryptography Mechanism

The system locks itself to the physical workstation by encrypting the motherboard/CPU processor ID.

### 5.1 Caching and Retrieving the WMI Processor ID

Retrieving hardware details via WMI (`ManagementObjectSearcher`) takes significant time (~100ms to 500ms). Because license checking occurs on every protected HTTP request, the processor ID is cached in memory after the first query:

```csharp
// Excerpt from Services/CryptoService.cs
private static string? _cachedProcessorId;

public static string GetProcessorId()
{
    if (_cachedProcessorId != null)
    {
        return _cachedProcessorId;
    }

    try
    {
#pragma warning disable CA1416 // WMI is Windows-only (this app is WinExe)
        using var searcher = new ManagementObjectSearcher(
            "SELECT ProcessorId FROM Win32_Processor");

        foreach (ManagementObject obj in searcher.Get())
        {
            var id = obj["ProcessorId"]?.ToString()?.Trim();
            if (!string.IsNullOrWhiteSpace(id))
            {
                _cachedProcessorId = id;
                return id;
            }
        }
#pragma warning restore CA1416
    }
    catch
    {
        // WMI blocked or unavailable
    }

    _cachedProcessorId = "UNKNOWN";
    return _cachedProcessorId;
}
```

### 5.2 AES-256 Encryption & Decryption

Encryption is keyed by a 256-bit derived key built from a compile-time secret. First-block initialization vectors (IVs) are generated randomly and prepended to the ciphertext block.

```csharp
// Excerpt from Services/CryptoService.cs
private const string MasterSecretKey = "AnzeePrivAI#Law$Hub@2024!Xcrypt9Key32B";

private static byte[] GetKeyBytes()
{
    using var sha = SHA256.Create();
    return sha.ComputeHash(Encoding.UTF8.GetBytes(MasterSecretKey));
}

public static string Encrypt(string plainText)
{
    using var aes = Aes.Create();
    aes.Key = GetKeyBytes();
    aes.GenerateIV();

    using var enc = aes.CreateEncryptor();
    var plain = Encoding.UTF8.GetBytes(plainText);
    var cipher = enc.TransformFinalBlock(plain, 0, plain.Length);

    var result = new byte[aes.IV.Length + cipher.Length];
    Buffer.BlockCopy(aes.IV, 0, result, 0, aes.IV.Length);
    Buffer.BlockCopy(cipher, 0, result, aes.IV.Length, cipher.Length);

    return Convert.ToBase64String(result);
}

public static string Decrypt(string base64CipherText)
{
    var data = Convert.FromBase64String(base64CipherText);

    using var aes = Aes.Create();
    aes.Key = GetKeyBytes();

    var iv = new byte[16];
    var cipher = new byte[data.Length - 16];
    Buffer.BlockCopy(data, 0, iv, 0, 16);
    Buffer.BlockCopy(data, 16, cipher, 0, cipher.Length);
    aes.IV = iv;

    using var dec = aes.CreateDecryptor();
    var plain = dec.TransformFinalBlock(cipher, 0, cipher.Length);
    return Encoding.UTF8.GetString(plain);
}
```

---

## 6. Startup, Registration, & Protection Workflows

Below are all logical startup and verification workflows used by the application, with matching code segments.

### Scenario 1: Startup License Check (`license.lic`)

When the application starts, it performs a local license verification check before deciding whether to direct the user's browser to the login dashboard or the registration page:

```csharp
// Excerpt from Services/LicenseService.cs
public LicenseCheckResult CheckLicense()
{
    if (!File.Exists(LicensePath))
    {
        _logger.LogInformation("license.lic not found — redirecting to registration.");
        return new LicenseCheckResult(false, "License file not found.");
    }

    try
    {
        var base64 = File.ReadAllText(LicensePath).Trim();
        var decryptedProcId = CryptoService.Decrypt(base64);
        var currentProcId = CryptoService.GetProcessorId();

        if (string.Equals(decryptedProcId, currentProcId, StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogInformation("License validated successfully for this machine.");
            return new LicenseCheckResult(true, "License is valid.");
        }

        _logger.LogWarning("License file does not match this machine.");
        return new LicenseCheckResult(false, "License is not valid for this machine.");
    }
    catch (Exception ex)
    {
        _logger.LogError(ex, "Failed to read or decrypt license.lic.");
        return new LicenseCheckResult(false, "License file is corrupt or unreadable.");
    }
}
```

---

### Scenario 2: User Registration (`/api/license/register`)

If no valid license file exists, the browser opens `/register.html`. Submitting details invokes the registration API. The server checks if the email is already registered on this physical workstation:

```csharp
// Excerpt from Program.cs
app.MapPost("/api/license/register", async (RegisterRequest request, DatabaseService db, EmailService email, LicenseService licenseService, ILogger<Program> logger) =>
{
    if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.ContactNum))
        return Results.BadRequest(new ApiResponse(false, Error: "Name, email, and phone number are required."));

    try
    {
        var procId          = CryptoService.GetProcessorId();
        var encryptedProcId = CryptoService.Encrypt(procId);
        var existingUser    = await db.FindUserAsync(request.Email, procId);

        if (existingUser is not null)
        {
            // Scenario 4: User is already registered and paid on this workstation
            if (existingUser.PaymentStatus is "Paid" or "Comped")
            {
                var newPlainKey  = CryptoService.GenerateUnlockKey();
                var newKeyHash   = CryptoService.HashUnlockKey(newPlainKey);

                // Update database key
                using (var conn = new SqlConnection(app.Configuration["LicenseDb"]))
                {
                    await conn.OpenAsync();
                    await conn.ExecuteAsync("UPDATE LicenseUsers SET UnlockKey = @Hash, IsLicensed = 0 WHERE Id = @Id",
                        new { Hash = newKeyHash, Id = existingUser.Id });
                }

                await email.SendUnlockKeyEmailAsync(request.Email, existingUser.Name, newPlainKey);
                return Results.Ok(new ApiResponse(true, Redirect: "/activate.html", Message: "Activation key emailed."));
            }
            else
            {
                return Results.Ok(new ApiResponse(true, Redirect: "/payment.html", Message: "Complete payment to receive license key."));
            }
        }

        // New user on this workstation
        var unlockKey     = CryptoService.GenerateUnlockKey();
        var unlockKeyHash = CryptoService.HashUnlockKey(unlockKey);
        var newUser = new LicenseUser(0, request.Name, request.Email, encryptedProcId, unlockKeyHash, false, "Pending", DateTime.UtcNow, null, request.OptEmail, request.ContactNum, request.OptContactNum);

        await db.InsertUserAsync(newUser);
        return Results.Ok(new ApiResponse(true, Redirect: "/payment.html"));
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Registration failed.");
        return Results.Problem("Registration failed.");
    }
});
```

---

### Scenario 3: License Payment (`/api/payment/process` or Stripe Checkout)

Payments can be processed via Stripe Checkout (creating an external session) or using the offline mock payment pipeline. The mock API modifies the user's status to `Paid`, generates a new activation key, hashes it, saves the hash in SQL, and emails the key to the client:

```csharp
// Excerpt from Program.cs
app.MapPost("/api/payment/process", async (PaymentRequest request, DatabaseService db, EmailService email, ILogger<Program> logger) =>
{
    if (string.IsNullOrWhiteSpace(request.Email))
        return Results.BadRequest(new ApiResponse(false, Error: "Email is required."));

    try
    {
        var procId = CryptoService.GetProcessorId();
        var user = await db.FindUserAsync(request.Email, procId);
        if (user is null)
            return Results.BadRequest(new ApiResponse(false, Error: "No registration found."));

        // Insert pending payment record
        var payment = new Payment(0, user.Id, 49.99m, "USD", request.CardHolderName, request.CardLast4, "Pending", DateTime.UtcNow, null);
        var paymentId = await db.InsertPaymentAsync(payment);

        // Execute successful payment logic
        await db.UpdatePaymentStatusAsync(paymentId, "Success");
        await db.SetPaymentStatusAsync(user.Id, "Paid");

        var newPlainKey = CryptoService.GenerateUnlockKey();
        var newKeyHash = CryptoService.HashUnlockKey(newPlainKey);

        using var conn = new SqlConnection(app.Configuration["LicenseDb"]);
        await conn.OpenAsync();
        await conn.ExecuteAsync("UPDATE LicenseUsers SET UnlockKey = @Hash WHERE Id = @Id", new { Hash = newKeyHash, Id = user.Id });

        await email.SendUnlockKeyEmailAsync(request.Email, user.Name, newPlainKey);
        return Results.Ok(new ApiResponse(true, Redirect: "/payment-success.html", Message: "Payment successful. Key emailed."));
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Payment failed.");
        return Results.Problem("Payment failed.");
    }
});
```

---

### Scenario 4: Workspace Activation (`/api/license/activate`)

Once the user receives their activation key via email, they input it into `/activate.html`. The server hashes the input key and matches it against database hashes. If a match is found on the matching machine and payment is verified, the server generates `license.lic` locally:

```csharp
// Excerpt from Program.cs
app.MapPost("/api/license/activate", async (ActivateRequest request, DatabaseService db, LicenseService licenseService, ILogger<Program> logger) =>
{
    if (string.IsNullOrWhiteSpace(request.UnlockKey))
        return Results.BadRequest(new ApiResponse(false, Error: "Unlock key is required."));

    try
    {
        var keyHash = CryptoService.HashUnlockKey(request.UnlockKey);
        var user    = await db.FindUserByUnlockKeyHashAsync(keyHash);

        if (user is null)
            return Results.BadRequest(new ApiResponse(false, Error: "Invalid key."));

        var procId = CryptoService.GetProcessorId();
        string storedProcId = CryptoService.Decrypt(user.EncryptedProcId);

        if (!string.Equals(storedProcId, procId, StringComparison.OrdinalIgnoreCase))
            return Results.BadRequest(new ApiResponse(false, Error: "This key is not valid for this machine."));

        if (user.PaymentStatus is not ("Paid" or "Comped"))
            return Results.BadRequest(new ApiResponse(false, Error: "Payment has not been completed."));

        // Write local license file & mark user as active in SQL
        licenseService.WriteLicense(user.EncryptedProcId);
        await db.SetLicensedAsync(user.Id);

        return Results.Ok(new ApiResponse(true, Redirect: "/", Message: "License activated."));
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Activation failed.");
        return Results.Problem("Activation failed.");
    }
});
```

---

### Scenario 5: Access Protection Middleware (Request Gate)

To block unauthorized clients from circumventing the login screen by navigating directly to dashboard files or invoking the AI inference endpoints, a custom interceptor middleware is registered at server initialization:

```csharp
// Excerpt from Program.cs
app.Use(async (context, next) =>
{
    var path = context.Request.Path.Value ?? "/";
    var lowerPath = path.ToLowerInvariant();

    // Whitelisted routes bypass license checks
    bool isAllowed =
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
        lowerPath == "/api/license/activate" ||
        lowerPath == "/api/payment/process" ||
        lowerPath == "/api/payment/create-stripe-session" ||
        lowerPath == "/api/payment/stripe-success";

    if (isAllowed)
    {
        await next();
        return;
    }

    var licenseService = context.RequestServices.GetRequiredService<LicenseService>();
    var licResult = licenseService.CheckLicense();

    if (licResult.IsValid)
    {
        await next();
        return;
    }

    // Intercept requests and enforce registration redirection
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
            redirect = "/register.html"
        });
    }
    else
    {
        context.Response.Redirect("/register.html");
    }
});
```

---

### Scenario 6: Multi-Instance Startup Check

When a second application instance is launched, it verifies if port 5055 is active. If active, it resolves the destination page depending on whether the local machine license is valid:

```csharp
// Excerpt from Program.cs
try
{
    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(1));
    using var client = new HttpClient();
    var response = await client.GetAsync("http://127.0.0.1:5055/api/health", cts.Token);

    if (response.IsSuccessStatusCode)
    {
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
            : "http://127.0.0.1:5055/register.html";

        Process.Start(new ProcessStartInfo { FileName = startUrl, UseShellExecute = true });
        Environment.Exit(0);
    }
}
catch
{
    // Port is free — start Kestrel normally
}
```

---

### Scenario 7: Heartbeat / Resource Watchdog Lifecycle

To prevent background hardware resource exhaustion (e.g. `llama-server.exe` utilizing local CPU/GPU cycles indefinitely), the application shuts down when all browser tabs are closed.

1.  **Frontend Ping**: Every loaded page initiates an active keepalive interval (managed in `chat-new.js`, `register.js`, etc.):
    ```javascript
    setInterval(function () {
      fetch("/api/ping?tabId=" + encodeURIComponent(tabId), {
        method: "POST",
      }).catch(function () {});
    }, 6000);
    ```
2.  **Frontend Close Beacon**: When a tab is closed or navigated away, it fires an unload beacon:
    ```javascript
    window.addEventListener("unload", function () {
      navigator.sendBeacon(
        "/api/client-disconnected?tabId=" + encodeURIComponent(tabId),
      );
    });
    ```
3.  **Backend Monitoring & Exit**: The C# server records tab state. A background monitor thread executes every 10 seconds. If no active tab pings are registered (allowing a 120-second grace period at startup), the process kills background LLM processes and exits:

    ```csharp
    // Excerpt from Program.cs
    _ = Task.Run(async () =>
    {
        while (true)
        {
            await Task.Delay(10000);
            if (DateTime.UtcNow - startupTime < TimeSpan.FromSeconds(120)) continue;

            var now = DateTime.UtcNow;
            foreach (var pair in activeTabs)
            {
                if (now - pair.Value > TimeSpan.FromSeconds(120))
                    activeTabs.TryRemove(pair.Key, out _);
            }

            if (activeTabs.IsEmpty || (now - lastPing > TimeSpan.FromSeconds(120)))
            {
                Console.WriteLine("No active browser tabs detected. Exiting.");
                engineRunner.Stop(); // Kill llama-server.exe
                Environment.Exit(0);
            }
        }
    });
    ```
