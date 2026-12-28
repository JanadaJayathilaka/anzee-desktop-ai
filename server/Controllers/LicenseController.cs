using System.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using System.Security.Cryptography;
using System.Text;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
using Stripe;
using Stripe.Checkout;

namespace AnzeeBackendAPI.Controllers
{
    [ApiController]
    [Route("api/license")]
    public class LicenseController : ControllerBase
    {
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string Code, DateTime ExpiresAt, int Attempts, bool Verified)> _otpCache = new(StringComparer.OrdinalIgnoreCase);

        public static string GetDbConnectionString()
        {
            return $"Server={Env("ANZEE_DB_SERVER")};Database={Env("ANZEE_DB_NAME")};User Id={Env("ANZEE_DB_USER")};Password={Env("ANZEE_DB_PASSWORD")};TrustServerCertificate=True;";
        }

        public static string Env(string key) => (Environment.GetEnvironmentVariable(key) ?? string.Empty).Trim().Trim('"');

        // ── Auto-initialize DB Tables on startup if needed ─────────────
        public static async Task EnsureTablesExistAsync()
        {
            try
            {
                var connStr = GetDbConnectionString();
                await using var conn = new SqlConnection(connStr);
                await conn.OpenAsync();

                var cmdText = @"
                IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Purchases')
                BEGIN
                    CREATE TABLE Purchases (
                        Id INT IDENTITY(1,1) PRIMARY KEY,
                        Email NVARCHAR(255) NOT NULL,
                        PaidAt DATETIME2 NOT NULL,
                        Status NVARCHAR(50) NOT NULL DEFAULT 'paid',
                        LicenseIssued BIT NOT NULL DEFAULT 0,
                        MachineId NVARCHAR(255) NULL,
                        StripeSessionId NVARCHAR(255) NULL
                    );
                END
                ELSE
                BEGIN
                    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Purchases') AND name = 'StripeSessionId')
                    BEGIN
                        ALTER TABLE Purchases ADD StripeSessionId NVARCHAR(255) NULL;
                    END
                END

                IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'LicenseUsers')
                BEGIN
                    CREATE TABLE LicenseUsers (
                        Id INT IDENTITY(1,1) PRIMARY KEY,
                        CusId NVARCHAR(255) NULL,
                        Name NVARCHAR(255) NULL,
                        Email NVARCHAR(255) NOT NULL,
                        EncryptedProcId NVARCHAR(MAX) NULL,
                        UnlockKey NVARCHAR(MAX) NULL,
                        IsLicensed BIT NOT NULL DEFAULT 0,
                        PaymentStatus NVARCHAR(50) NOT NULL DEFAULT 'Pending',
                        CreatedAt DATETIME2 NOT NULL DEFAULT GETUTCDATE(),
                        ActivatedAt DATETIME2 NULL,
                        UnlockKeyCreatedAt DATETIME2 NULL,
                        ContactNum NVARCHAR(50) NULL,
                        Country NVARCHAR(100) NULL,
                        PostalCode NVARCHAR(50) NULL,
                        street1 NVARCHAR(255) NULL,
                        street2 NVARCHAR(255) NULL,
                        city NVARCHAR(100) NULL,
                        State NVARCHAR(100) NULL,
                        PromoCode NVARCHAR(100) NULL,
                        OS NVARCHAR(100) NULL,
                        AIEngines INT NULL,
                        Quantity INT NULL,
                        Product NVARCHAR(255) NULL,
                        ProductVersion NVARCHAR(50) NULL
                    );
                END
                ELSE
                BEGIN
                    EXEC('BEGIN TRY ALTER TABLE LicenseUsers ALTER COLUMN CusId NVARCHAR(255) NULL; END TRY BEGIN CATCH END CATCH');
                    EXEC('BEGIN TRY ALTER TABLE LicenseUsers ALTER COLUMN EncryptedProcId NVARCHAR(MAX) NULL; END TRY BEGIN CATCH END CATCH');
                    EXEC('BEGIN TRY ALTER TABLE LicenseUsers ALTER COLUMN UnlockKey NVARCHAR(MAX) NULL; END TRY BEGIN CATCH END CATCH');
                    EXEC('BEGIN TRY ALTER TABLE LicenseUsers ALTER COLUMN ContactNum NVARCHAR(50) NULL; END TRY BEGIN CATCH END CATCH');
                    EXEC('BEGIN TRY ALTER TABLE LicenseUsers ALTER COLUMN street1 NVARCHAR(255) NULL; END TRY BEGIN CATCH END CATCH');
                    EXEC('BEGIN TRY ALTER TABLE LicenseUsers ALTER COLUMN street2 NVARCHAR(255) NULL; END TRY BEGIN CATCH END CATCH');
                    EXEC('BEGIN TRY ALTER TABLE LicenseUsers ALTER COLUMN city NVARCHAR(100) NULL; END TRY BEGIN CATCH END CATCH');
                    EXEC('BEGIN TRY ALTER TABLE LicenseUsers ALTER COLUMN Country NVARCHAR(100) NULL; END TRY BEGIN CATCH END CATCH');
                    EXEC('BEGIN TRY ALTER TABLE LicenseUsers ALTER COLUMN PostalCode NVARCHAR(50) NULL; END TRY BEGIN CATCH END CATCH');
                    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('LicenseUsers') AND name = 'State')
                    BEGIN
                        ALTER TABLE LicenseUsers ADD State NVARCHAR(100) NULL;
                    END
                    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('LicenseUsers') AND name = 'PromoCode')
                    BEGIN
                        ALTER TABLE LicenseUsers ADD PromoCode NVARCHAR(100) NULL;
                    END
                END

                IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'TempCusOrder')
                BEGIN
                    CREATE TABLE TempCusOrder (
                        id NVARCHAR(50) PRIMARY KEY,
                        TOrderId NVARCHAR(50) NOT NULL,
                        TCusId NVARCHAR(50) NOT NULL
                    );
                END

                IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Customers')
                BEGIN
                    CREATE TABLE Customers (
                        Id INT IDENTITY(1,1) PRIMARY KEY,
                        CusId NVARCHAR(50) NULL,
                        Email NVARCHAR(255) NULL,
                        FName NVARCHAR(100) NULL,
                        LName NVARCHAR(100) NULL,
                        Phone NVARCHAR(50) NULL,
                        AdrsLin1 NVARCHAR(255) NULL,
                        AdrsLin2 NVARCHAR(255) NULL,
                        Country NVARCHAR(100) NULL,
                        ZipCode NVARCHAR(50) NULL,
                        City NVARCHAR(100) NULL,
                        Crtd DATETIME2 NULL DEFAULT GETUTCDATE(),
                        Sts NVARCHAR(50) NULL DEFAULT 'Active'
                    );
                END

                IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'CusOrder')
                BEGIN
                    CREATE TABLE CusOrder (
                        id NVARCHAR(50) PRIMARY KEY,
                        CusId NVARCHAR(50) NOT NULL,
                        OrderId NVARCHAR(50) NOT NULL
                    );
                END

                IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'USStateTaxRates')
                BEGIN
                    CREATE TABLE USStateTaxRates (
                        Id INT IDENTITY(1,1) PRIMARY KEY,
                        StateCode VARCHAR(2) NOT NULL UNIQUE,
                        StateName NVARCHAR(100) NULL,
                        AverageTaxRate DECIMAL(18,6) NOT NULL DEFAULT 0.0
                    );
                END

                IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Items')
                BEGIN
                    CREATE TABLE Items (
                        Id INT IDENTITY(1,1) PRIMARY KEY,
                        Description NVARCHAR(255) NOT NULL,
                        Price DECIMAL(18,2) NOT NULL DEFAULT 0.00
                    );
                END

                IF NOT EXISTS (SELECT 1 FROM sys.procedures WHERE name = 'GetItemById')
                BEGIN
                    EXEC('CREATE PROCEDURE GetItemById @ID INT AS BEGIN SELECT Id, Description, Price FROM Items WHERE Id = @ID; END');
                END

                IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'EmailOtps')
                BEGIN
                    CREATE TABLE EmailOtps (
                        Id INT IDENTITY(1,1) PRIMARY KEY,
                        Email NVARCHAR(255) NOT NULL,
                        OtpCode NVARCHAR(50) NOT NULL,
                        ExpiresAt DATETIME2 NOT NULL,
                        Attempts INT NOT NULL DEFAULT 0,
                        Verified BIT NOT NULL DEFAULT 0,
                        CreatedAt DATETIME2 NOT NULL DEFAULT GETUTCDATE()
                    );
                    CREATE INDEX IX_EmailOtps_Email ON EmailOtps(Email);
                END";

                await using var cmd = new SqlCommand(cmdText, conn);
                await cmd.ExecuteNonQueryAsync();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"DB Schema Init Warning: {ex.Message}");
            }
        }

        // ── Helper to fetch customer details from Customers & LicenseUsers ─
        public static async Task<CustomerDetailsResult> GetCustomerDetailsAsync(SqlConnection conn, string email)
        {
            var res = new CustomerDetailsResult();
            var cleanEmail = email.Trim();

            try
            {
                // 1. Check Customers table
                var custCmd = new SqlCommand(@"
                    SELECT TOP 1 CusId, FName, LName, Phone, AdrsLin1, AdrsLin2, Country, ZipCode, City 
                    FROM Customers 
                    WHERE Email = @Email 
                    ORDER BY Id DESC", conn);
                custCmd.Parameters.AddWithValue("@Email", cleanEmail);
                await using var custReader = await custCmd.ExecuteReaderAsync();
                if (await custReader.ReadAsync())
                {
                    res.UserFound = true;
                    res.CusId = custReader.IsDBNull(0) ? null : custReader.GetString(0);
                    res.FirstName = custReader.IsDBNull(1) ? null : custReader.GetString(1);
                    res.LastName = custReader.IsDBNull(2) ? null : custReader.GetString(2);
                    res.ContactNum = custReader.IsDBNull(3) ? null : custReader.GetString(3);
                    res.Street1 = custReader.IsDBNull(4) ? null : custReader.GetString(4);
                    res.Street2 = custReader.IsDBNull(5) ? null : custReader.GetString(5);
                    res.Country = custReader.IsDBNull(6) ? null : custReader.GetString(6);
                    res.PostalCode = custReader.IsDBNull(7) ? null : custReader.GetString(7);
                    res.City = custReader.IsDBNull(8) ? null : custReader.GetString(8);
                    res.Name = $"{res.FirstName} {res.LastName}".Trim();
                }
                custReader.Close();

                // 2. Check LicenseUsers table (fill gaps and check payment/license status)
                var licCmd = new SqlCommand(@"
                    SELECT TOP 1 CusId, Name, ContactNum, street1, street2, city, Country, PostalCode, PaymentStatus, IsLicensed 
                    FROM LicenseUsers 
                    WHERE Email = @Email 
                    ORDER BY Id DESC", conn);
                licCmd.Parameters.AddWithValue("@Email", cleanEmail);
                await using var licReader = await licCmd.ExecuteReaderAsync();
                if (await licReader.ReadAsync())
                {
                    res.UserFound = true;
                    if (string.IsNullOrWhiteSpace(res.CusId) && !licReader.IsDBNull(0)) res.CusId = licReader.GetString(0);
                    var licName = licReader.IsDBNull(1) ? null : licReader.GetString(1);
                    if (string.IsNullOrWhiteSpace(res.Name) && !string.IsNullOrWhiteSpace(licName))
                    {
                        res.Name = licName;
                        var parts = licName.Trim().Split(' ');
                        res.FirstName = parts[0];
                        res.LastName = parts.Length > 1 ? string.Join(" ", parts.Skip(1)) : "";
                    }
                    if (string.IsNullOrWhiteSpace(res.ContactNum) && !licReader.IsDBNull(2)) res.ContactNum = licReader.GetString(2);
                    if (string.IsNullOrWhiteSpace(res.Street1) && !licReader.IsDBNull(3)) res.Street1 = licReader.GetString(3);
                    if (string.IsNullOrWhiteSpace(res.Street2) && !licReader.IsDBNull(4)) res.Street2 = licReader.GetString(4);
                    if (string.IsNullOrWhiteSpace(res.City) && !licReader.IsDBNull(5)) res.City = licReader.GetString(5);
                    if (string.IsNullOrWhiteSpace(res.Country) && !licReader.IsDBNull(6)) res.Country = licReader.GetString(6);
                    if (string.IsNullOrWhiteSpace(res.PostalCode) && !licReader.IsDBNull(7)) res.PostalCode = licReader.GetString(7);

                    var payStatus = licReader.IsDBNull(8) ? "" : licReader.GetString(8);
                    bool isLicensed = !licReader.IsDBNull(9) && licReader.GetBoolean(9);
                    if (payStatus is "Paid" or "Comped" || isLicensed)
                    {
                        res.IsPaid = true;
                    }
                }
                licReader.Close();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Customer Lookup Warning] {ex.Message}");
            }

            return res;
        }

        // ── POST /api/license/send-otp ────────────────────────────────
        [HttpPost("send-otp")]
        public async Task<IActionResult> SendOtp([FromBody] SendOtpReq req)
        {
            if (string.IsNullOrWhiteSpace(req?.Email) || !req.Email.Contains('@'))
                return BadRequest(new { success = false, error = "A valid email address is required." });

            var cleanEmail = req.Email.Trim().ToLowerInvariant();
            var otpCode = RandomNumberGenerator.GetInt32(100000, 1000000).ToString("D6");
            var expiresAt = DateTime.UtcNow.AddMinutes(30);

            // In-memory fallback tracking
            _otpCache[cleanEmail] = (otpCode, expiresAt, 0, false);

            // Persist to DB if connected
            try
            {
                var connStr = GetDbConnectionString();
                await using var conn = new SqlConnection(connStr);
                await conn.OpenAsync();

                var invalidateCmd = new SqlCommand("UPDATE EmailOtps SET Verified = 1 WHERE Email = @Email AND Verified = 0", conn);
                invalidateCmd.Parameters.AddWithValue("@Email", cleanEmail);
                await invalidateCmd.ExecuteNonQueryAsync();

                var insertCmd = new SqlCommand("INSERT INTO EmailOtps (Email, OtpCode, ExpiresAt, Attempts, Verified, CreatedAt) VALUES (@Email, @OtpCode, @ExpiresAt, 0, 0, GETUTCDATE())", conn);
                insertCmd.Parameters.AddWithValue("@Email", cleanEmail);
                insertCmd.Parameters.AddWithValue("@OtpCode", otpCode);
                insertCmd.Parameters.AddWithValue("@ExpiresAt", expiresAt);
                await insertCmd.ExecuteNonQueryAsync();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[OTP DB Warning] {ex.Message}");
            }

            // Send via Brevo SMTP
            try
            {
                await SendOtpEmailAsync(cleanEmail, otpCode);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[SMTP OTP Error] {ex.Message}");
                Console.WriteLine($"[DEV OTP for {cleanEmail}]: {otpCode}");
                return Ok(new { success = true, message = "Verification code generated and sent.", devOtp = string.IsNullOrWhiteSpace(Env("ANZEE_SMTP_KEY")) ? otpCode : null });
            }

            return Ok(new { success = true, message = "Verification code sent to your email address." });
        }

        // ── POST /api/license/verify-otp ──────────────────────────────
        [HttpPost("verify-otp")]
        public async Task<IActionResult> VerifyOtp([FromBody] VerifyOtpReq req)
        {
            if (string.IsNullOrWhiteSpace(req?.Email) || string.IsNullOrWhiteSpace(req?.Otp))
                return BadRequest(new { success = false, verified = false, error = "Email and verification code are required." });

            var cleanEmail = req.Email.Trim().ToLowerInvariant();
            var cleanOtp = req.Otp.Trim();

            bool matched = false;

            // Check database first
            try
            {
                var connStr = GetDbConnectionString();
                await using var conn = new SqlConnection(connStr);
                await conn.OpenAsync();

                var selectCmd = new SqlCommand(@"
                    SELECT TOP 1 Id, OtpCode, ExpiresAt, Attempts, Verified 
                    FROM EmailOtps 
                    WHERE Email = @Email AND Verified = 0 
                    ORDER BY Id DESC", conn);
                selectCmd.Parameters.AddWithValue("@Email", cleanEmail);
                await using var reader = await selectCmd.ExecuteReaderAsync();

                if (await reader.ReadAsync())
                {
                    var id = reader.GetInt32(0);
                    var dbOtp = reader.GetString(1);
                    var expiresAt = reader.GetDateTime(2);
                    var attempts = reader.GetInt32(3);
                    reader.Close();

                    if (attempts >= 5)
                    {
                        return BadRequest(new { success = false, verified = false, error = "Maximum verification attempts exceeded. Please request a new code." });
                    }

                    if (DateTime.UtcNow > expiresAt)
                    {
                        return BadRequest(new { success = false, verified = false, error = "Verification code has expired. Please request a new code." });
                    }

                    if (string.Equals(cleanOtp, dbOtp, StringComparison.Ordinal))
                    {
                        matched = true;
                        var markCmd = new SqlCommand("UPDATE EmailOtps SET Verified = 1 WHERE Id = @Id", conn);
                        markCmd.Parameters.AddWithValue("@Id", id);
                        await markCmd.ExecuteNonQueryAsync();
                    }
                    else
                    {
                        var incCmd = new SqlCommand("UPDATE EmailOtps SET Attempts = Attempts + 1 WHERE Id = @Id", conn);
                        incCmd.Parameters.AddWithValue("@Id", id);
                        await incCmd.ExecuteNonQueryAsync();
                    }
                }
                else
                {
                    reader.Close();
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[OTP DB Verify Warning] {ex.Message}");
            }

            // In-memory fallback if not matched via DB
            if (!matched && _otpCache.TryGetValue(cleanEmail, out var cached))
            {
                if (!cached.Verified && cached.Attempts < 5)
                {
                    if (DateTime.UtcNow <= cached.ExpiresAt)
                    {
                        if (string.Equals(cleanOtp, cached.Code, StringComparison.Ordinal))
                        {
                            matched = true;
                            _otpCache[cleanEmail] = (cached.Code, cached.ExpiresAt, cached.Attempts, true);
                        }
                        else
                        {
                            _otpCache[cleanEmail] = (cached.Code, cached.ExpiresAt, cached.Attempts + 1, false);
                        }
                    }
                    else
                    {
                        return BadRequest(new { success = false, verified = false, error = "Verification code has expired. Please request a new code." });
                    }
                }
                else if (cached.Attempts >= 5)
                {
                    return BadRequest(new { success = false, verified = false, error = "Maximum verification attempts exceeded. Please request a new code." });
                }
            }

            if (!matched)
            {
                return BadRequest(new { success = false, verified = false, error = "Invalid verification code. Please check your email and try again." });
            }

            // OTP verified! Check database for existing customer records
            CustomerDetailsResult userDetails = new();
            try
            {
                var connStr = GetDbConnectionString();
                await using var conn = new SqlConnection(connStr);
                await conn.OpenAsync();
                userDetails = await GetCustomerDetailsAsync(conn, cleanEmail);

                if (userDetails.IsPaid)
                {
                    var unlockKey = GenerateUnlockKey();
                    var unlockKeyHash = HashUnlockKey(unlockKey);

                    var updateCmd = new SqlCommand("UPDATE LicenseUsers SET UnlockKey = @Hash, UnlockKeyCreatedAt = GETUTCDATE() WHERE Email = @Email", conn);
                    updateCmd.Parameters.AddWithValue("@Hash", unlockKeyHash);
                    updateCmd.Parameters.AddWithValue("@Email", cleanEmail);
                    await updateCmd.ExecuteNonQueryAsync();

                    string? autoLicenseKey = null;
                    if (!string.IsNullOrWhiteSpace(req.MachineId))
                    {
                        try
                        {
                            string privateKeyPem = Env("ANZEE_RSA_PRIVATE_KEY");
                            if (!string.IsNullOrWhiteSpace(privateKeyPem))
                            {
                                using var rsa = GetRsaPrivateKey(privateKeyPem);
                                var licenseData = $"{cleanEmail}|{req.MachineId.Trim()}";
                                var dataBytes = Encoding.UTF8.GetBytes(licenseData);
                                var signatureBytes = rsa.SignData(dataBytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                                var base64Sig = Convert.ToBase64String(signatureBytes);
                                autoLicenseKey = $"{licenseData}|{base64Sig}";

                                var actCmd = new SqlCommand("UPDATE LicenseUsers SET IsLicensed = 1, ActivatedAt = GETUTCDATE(), EncryptedProcId = @ProcId WHERE Email = @Email", conn);
                                actCmd.Parameters.AddWithValue("@ProcId", req.MachineId.Trim());
                                actCmd.Parameters.AddWithValue("@Email", cleanEmail);
                                await actCmd.ExecuteNonQueryAsync();
                            }
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"[VerifyOtp Auto-Activate Warning] {ex.Message}");
                        }
                    }

                    return Ok(new
                    {
                        success = true,
                        verified = true,
                        exists = true,
                        alreadyPaidOnMachine = true,
                        licenseKey = autoLicenseKey,
                        redirect = "/",
                        message = "Your email has an active license! Workspace activated.",
                        user = userDetails.UserObj
                    });
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[VerifyOtp Customer Lookup Warning] {ex.Message}");
            }

            return Ok(new
            {
                success = true,
                verified = true,
                exists = userDetails.UserFound,
                alreadyPaidOnMachine = false,
                message = userDetails.UserFound ? "Account found. Existing details loaded from server." : "Email verified successfully.",
                user = userDetails.UserObj
            });
        }

        // ── GET /api/license/check-email ──────────────────────────────
        [HttpGet("check-email")]
        public async Task<IActionResult> CheckEmail([FromQuery] string email, [FromQuery] string? machineId)
        {
            if (string.IsNullOrWhiteSpace(email))
                return BadRequest(new { available = false, error = "Email is required." });

            var cleanEmail = email.Trim();
            var connStr = GetDbConnectionString();
            await using var conn = new SqlConnection(connStr);
            await conn.OpenAsync();

            var userDetails = await GetCustomerDetailsAsync(conn, cleanEmail);
            if (userDetails.UserFound)
            {
                if (userDetails.IsPaid)
                {
                    var unlockKey = GenerateUnlockKey();
                    var unlockKeyHash = HashUnlockKey(unlockKey);

                    var updateCmd = new SqlCommand("UPDATE LicenseUsers SET UnlockKey = @Hash, UnlockKeyCreatedAt = GETUTCDATE() WHERE Email = @Email", conn);
                    updateCmd.Parameters.AddWithValue("@Hash", unlockKeyHash);
                    updateCmd.Parameters.AddWithValue("@Email", cleanEmail);
                    await updateCmd.ExecuteNonQueryAsync();

                    return Ok(new { available = false, alreadyPaidOnMachine = true, redirect = "/", message = "Email registered with active license.", user = userDetails.UserObj });
                }

                return Ok(new { available = false, alreadyPaidOnMachine = false, redirect = "/payment.html", message = "Registration found. Please complete payment.", user = userDetails.UserObj });
            }

            return Ok(new { available = true });
        }

        // ── GET /api/license/user-record ──────────────────────────────
        [HttpGet("user-record")]
        public async Task<IActionResult> GetUserRecord([FromQuery] string email)
        {
            if (string.IsNullOrWhiteSpace(email))
                return BadRequest(new { success = false, error = "Email is required." });

            var cleanEmail = email.Trim();
            var connStr = GetDbConnectionString();
            if (string.IsNullOrWhiteSpace(connStr))
                return StatusCode(500, new { success = false, error = "Database connection is not configured." });

            try
            {
                await using var conn = new SqlConnection(connStr);
                await conn.OpenAsync();

                const string sql = @"
                    SELECT TOP 1
                        Id, RefID, CusId, Name, Email, EncryptedProcId, UnlockKey,
                        IsLicensed, PaymentStatus, CreatedAt, ActivatedAt,
                        PostalCode, ContactNum, State, Country, PromoCode, OS,
                        AIEngines, Quantity, street1, street2, city,
                        UnlockKeyCreatedAt, Product, ProductVersion, EmailVerified
                    FROM dbo.LicenseUsers
                    WHERE LOWER(Email) = LOWER(@Email)
                    ORDER BY Id DESC";

                await using var cmd = new SqlCommand(sql, conn);
                cmd.Parameters.AddWithValue("@Email", cleanEmail);

                await using var reader = await cmd.ExecuteReaderAsync();
                if (!await reader.ReadAsync())
                {
                    return NotFound(new { success = false, error = "License user record not found." });
                }

                static string? GetStr(SqlDataReader r, int idx) => r.IsDBNull(idx) ? null : r.GetValue(idx).ToString();
                static int? GetInt(SqlDataReader r, int idx) => r.IsDBNull(idx) ? null : Convert.ToInt32(r.GetValue(idx));
                static bool GetBool(SqlDataReader r, int idx) => !r.IsDBNull(idx) && Convert.ToBoolean(r.GetValue(idx));
                static DateTime? GetDt(SqlDataReader r, int idx) => r.IsDBNull(idx) ? null : r.GetDateTime(idx);

                var record = new
                {
                    id = reader.GetInt32(0),
                    refID = GetStr(reader, 1),
                    cusId = GetStr(reader, 2),
                    name = GetStr(reader, 3),
                    email = GetStr(reader, 4),
                    encryptedProcId = GetStr(reader, 5),
                    unlockKey = GetStr(reader, 6),
                    isLicensed = GetBool(reader, 7),
                    paymentStatus = GetStr(reader, 8),
                    createdAt = GetDt(reader, 9),
                    activatedAt = GetDt(reader, 10),
                    postalCode = GetStr(reader, 11),
                    contactNum = GetStr(reader, 12),
                    state = GetStr(reader, 13),
                    country = GetStr(reader, 14),
                    promoCode = GetStr(reader, 15),
                    os = GetStr(reader, 16),
                    aiEngines = GetInt(reader, 17),
                    quantity = GetInt(reader, 18),
                    street1 = GetStr(reader, 19),
                    street2 = GetStr(reader, 20),
                    city = GetStr(reader, 21),
                    unlockKeyCreatedAt = GetDt(reader, 22),
                    product = GetStr(reader, 23),
                    productVersion = GetStr(reader, 24),
                    emailVerified = GetInt(reader, 25)
                };

                return Ok(new { success = true, record });
            }
            catch (SqlException ex)
            {
                Console.WriteLine($"[LicenseController] GetUserRecord SQL Error ({ex.Number}): {ex.Message}");
                return StatusCode(500, new { success = false, error = "Failed to query license user record." });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[LicenseController] GetUserRecord Error: {ex.Message}");
                return StatusCode(500, new { success = false, error = "Unexpected error loading license user record." });
            }
        }

        // ── POST /api/license/register ───────────────────────────────
        [HttpPost("register")]
        public async Task<IActionResult> Register([FromBody] RegisterReq req)
        {
            if (string.IsNullOrWhiteSpace(req.Name) || string.IsNullOrWhiteSpace(req.Email))
                return BadRequest(new { success = false, error = "Name and email are required." });

            var connStr = GetDbConnectionString();
            await using var conn = new SqlConnection(connStr);
            await conn.OpenAsync();

            var unlockKey = GenerateUnlockKey();
            var unlockKeyHash = HashUnlockKey(unlockKey);

            var checkCmd = new SqlCommand("SELECT Id, PaymentStatus FROM LicenseUsers WHERE Email = @Email", conn);
            checkCmd.Parameters.AddWithValue("@Email", req.Email.Trim());
            await using var reader = await checkCmd.ExecuteReaderAsync();

            if (await reader.ReadAsync())
            {
                int userId = reader.GetInt32(0);
                string paymentStatus = reader.GetString(1);
                reader.Close();

                if (paymentStatus is "Paid" or "Comped")
                {
                    var updateCmd = new SqlCommand("UPDATE LicenseUsers SET UnlockKey = @Hash, UnlockKeyCreatedAt = GETUTCDATE() WHERE Id = @Id", conn);
                    updateCmd.Parameters.AddWithValue("@Hash", unlockKeyHash);
                    updateCmd.Parameters.AddWithValue("@Id", userId);
                    await updateCmd.ExecuteNonQueryAsync();

                    return Ok(new { success = true, redirect = "/", message = "Account registered with active license." });
                }

                // If user is pending payment, do NOT issue or email key yet
                return Ok(new { success = true, redirect = "/payment.html", message = "Registration found. Please complete payment to receive your activation key." });
            }

            reader.Close();

            var insertCmd = new SqlCommand(@"
                INSERT INTO LicenseUsers (CusId, Name, Email, EncryptedProcId, ContactNum, UnlockKey, PaymentStatus, IsLicensed, CreatedAt, UnlockKeyCreatedAt, street1, street2, city, Country, PostalCode)
                VALUES (@CusId, @Name, @Email, '', @ContactNum, '', 'Pending', 0, GETUTCDATE(), GETUTCDATE(), '', '', '', '', '')", conn);
            insertCmd.Parameters.AddWithValue("@CusId", req.Email.Trim());
            insertCmd.Parameters.AddWithValue("@Name", req.Name);
            insertCmd.Parameters.AddWithValue("@Email", req.Email.Trim());
            insertCmd.Parameters.AddWithValue("@ContactNum", req.ContactNum ?? "");
            await insertCmd.ExecuteNonQueryAsync();

            return Ok(new { success = true, redirect = "/payment.html", message = "User registered successfully. Please proceed to payment." });
        }

        // ── POST /api/license/resend-key ──────────────────────────────
        [HttpPost("resend-key")]
        public async Task<IActionResult> ResendKey([FromBody] ResendKeyReq req)
        {
            if (string.IsNullOrWhiteSpace(req.Email))
                return BadRequest(new { success = false, error = "Email is required." });

            var email = req.Email.Trim();
            var connStr = GetDbConnectionString();
            await using var conn = new SqlConnection(connStr);
            await conn.OpenAsync();

            var cmd = new SqlCommand("SELECT Name, PaymentStatus FROM LicenseUsers WHERE Email = @Email", conn);
            cmd.Parameters.AddWithValue("@Email", email);
            await using var reader = await cmd.ExecuteReaderAsync();

            if (!await reader.ReadAsync())
            {
                return BadRequest(new { success = false, error = "No registration found for this email address. Please register first." });
            }

            var name = reader.IsDBNull(0) ? "Valued Customer" : reader.GetString(0);
            var paymentStatus = reader.IsDBNull(1) ? "Pending" : reader.GetString(1);
            reader.Close();

            // Enforce payment gate: only paid or comped users can receive an unlock key
            if (!string.Equals(paymentStatus, "Paid", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(paymentStatus, "Comped", StringComparison.OrdinalIgnoreCase))
            {
                return StatusCode(402, new { success = false, error = "Payment has not been completed for this registration. Please complete checkout before requesting an activation key." });
            }

            var unlockKey = GenerateUnlockKey();
            var unlockKeyHash = HashUnlockKey(unlockKey);

            var updateCmd = new SqlCommand("UPDATE LicenseUsers SET UnlockKey = @Hash, UnlockKeyCreatedAt = GETUTCDATE() WHERE Email = @Email", conn);
            updateCmd.Parameters.AddWithValue("@Hash", unlockKeyHash);
            updateCmd.Parameters.AddWithValue("@Email", email);
            await updateCmd.ExecuteNonQueryAsync();

            try
            {
                await SendEmailAsync(email, name, unlockKey);
                return Ok(new { success = true, message = $"Unlock key emailed to {email}." });
            }
            catch (Exception ex)
            {
                return BadRequest(new { success = false, error = $"Failed to send email: {ex.Message}" });
            }
        }

        // ── POST /api/license/activate ───────────────────────────────
        [HttpPost("activate")]
        public async Task<IActionResult> Activate([FromBody] ActivateReq req)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(req.UnlockKey) || string.IsNullOrWhiteSpace(req.MachineId))
                    return BadRequest(new { success = false, error = "Unlock key and MachineId are required." });

                var keyHash = HashUnlockKey(req.UnlockKey.Trim());
                var connStr = GetDbConnectionString();
                await using var conn = new SqlConnection(connStr);
                await conn.OpenAsync();

                var cmd = new SqlCommand("SELECT Email, PaymentStatus FROM LicenseUsers WHERE UnlockKey = @Hash", conn);
                cmd.Parameters.AddWithValue("@Hash", keyHash);
                await using var reader = await cmd.ExecuteReaderAsync();

                if (!await reader.ReadAsync())
                {
                    return BadRequest(new { success = false, error = "Bad Passcode" });
                }

                string email = reader.GetString(0);
                string paymentStatus = reader.GetString(1);
                reader.Close();

                // ── PAYMENT VERIFICATION GATE ──
                if (!string.Equals(paymentStatus, "Paid", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(paymentStatus, "Comped", StringComparison.OrdinalIgnoreCase))
                {
                    return StatusCode(402, new { success = false, error = "Payment has not been completed for this registration. Please complete checkout before activating." });
                }

                // Sign License with RSA Private Key
                string privateKeyPem = Env("ANZEE_RSA_PRIVATE_KEY");
                using var rsa = GetRsaPrivateKey(privateKeyPem);

                var licenseData = $"{email}|{req.MachineId}";
                var dataBytes = Encoding.UTF8.GetBytes(licenseData);
                var signatureBytes = rsa.SignData(dataBytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                var base64Sig = Convert.ToBase64String(signatureBytes);

                var fullLicensePayload = $"{licenseData}|{base64Sig}";

                // Update user status
                var updateCmd = new SqlCommand("UPDATE LicenseUsers SET IsLicensed = 1, ActivatedAt = GETUTCDATE(), EncryptedProcId = @ProcId WHERE Email = @Email", conn);
                updateCmd.Parameters.AddWithValue("@ProcId", req.MachineId);
                updateCmd.Parameters.AddWithValue("@Email", email);
                await updateCmd.ExecuteNonQueryAsync();

                return Ok(new { success = true, licenseKey = fullLicensePayload, redirect = "/" });
            }
            catch (Exception ex)
            {
                return BadRequest(new { success = false, error = $"Activation error: {ex.Message}" });
            }
        }

        // ── POST /api/payment/create-payment-intent ─────────────────
        [HttpPost("/api/payment/create-payment-intent")]
        public async Task<IActionResult> CreatePaymentIntent([FromBody] PaymentIntentReq req)
        {
            try
            {
                var stripeKey = Env("ANZEE_STRIPE_KEY");
                if (string.IsNullOrWhiteSpace(stripeKey))
                {
                    return BadRequest(new { success = false, error = "Stripe secret key (ANZEE_STRIPE_KEY) is not configured on the server." });
                }

                bool isTestKey = stripeKey.StartsWith("sk_test_", StringComparison.OrdinalIgnoreCase);
                var publishableKey = Env("ANZEE_STRIPE_PUBLISHABLE_KEY");
                if (string.IsNullOrWhiteSpace(publishableKey) && isTestKey)
                {
                    publishableKey = "pk_test_pUKPwKfieFQWjBPmX9zS1Lbw00JqTjHhlF";
                }

                if (string.IsNullOrWhiteSpace(publishableKey))
                {
                    return BadRequest(new { success = false, error = "Stripe publishable key (ANZEE_STRIPE_PUBLISHABLE_KEY) is not configured on the server." });
                }

                StripeConfiguration.ApiKey = stripeKey;

                long minAmount = (isTestKey || !string.IsNullOrWhiteSpace(req.AccountNumber)) ? 50 : 1000;
                long unitAmount = (req.Amount.HasValue && req.Amount.Value >= minAmount) ? req.Amount.Value : 1998;
                int qty = (req.Qty.HasValue && req.Qty.Value > 0) ? req.Qty.Value : 1;
                int aiEnginesNos = (req.AiEnginesNos.HasValue && req.AiEnginesNos.Value > 0) ? req.AiEnginesNos.Value : 1;

                var metadata = new Dictionary<string, string>
                {
                    { "email", req.Email?.Trim() ?? "" },
                    { "name", req.Name?.Trim() ?? "Customer" },
                    { "qty", qty.ToString() },
                    { "aiEnginesNos", aiEnginesNos.ToString() },
                    { "machineId", req.MachineId?.Trim() ?? "" }
                };

                if (!string.IsNullOrWhiteSpace(req.PostalCode))
                {
                    metadata["postalCode"] = req.PostalCode.Trim();
                }

                string? description = null;
                if (!string.IsNullOrWhiteSpace(req.AccountNumber))
                {
                    metadata["accountNumber"] = req.AccountNumber.Trim();
                    description = $"Wallet top-up for Customer Account {req.AccountNumber.Trim()}";
                }

                var options = new PaymentIntentCreateOptions
                {
                    Amount = unitAmount,
                    Currency = "usd",
                    AutomaticPaymentMethods = new PaymentIntentAutomaticPaymentMethodsOptions
                    {
                        Enabled = true
                    },
                    ReceiptEmail = string.IsNullOrWhiteSpace(req.Email) ? null : req.Email.Trim(),
                    Description = description,
                    Metadata = metadata
                };

                var service = new PaymentIntentService();
                var paymentIntent = await service.CreateAsync(options);

                decimal dollars = unitAmount / 100m;
                string formattedAmount = $"USD {dollars:F2}";

                return Ok(new
                {
                    clientSecret = paymentIntent.ClientSecret,
                    paymentIntentId = paymentIntent.Id,
                    publishableKey = publishableKey,
                    amount = unitAmount,
                    amountFormatted = formattedAmount
                });
            }
            catch (StripeException sex)
            {
                return BadRequest(new { success = false, error = sex.StripeError?.Message ?? sex.Message });
            }
            catch (Exception ex)
            {
                return BadRequest(new { success = false, error = $"Stripe payment intent creation failed: {ex.Message}" });
            }
        }

        // ── POST /api/payment/create-stripe-session ──────────────────
        [HttpPost("/api/payment/create-stripe-session")]
        public IActionResult CreateStripeSession([FromBody] StripeSessionReq req)
        {
            try
            {
                var stripeKey = Env("ANZEE_STRIPE_KEY");
                if (string.IsNullOrWhiteSpace(stripeKey))
                {
                    return BadRequest(new { success = false, error = "Stripe secret key (ANZEE_STRIPE_KEY) is not configured on the server." });
                }

                StripeConfiguration.ApiKey = stripeKey;

                bool isTestKey = stripeKey.StartsWith("sk_test_", StringComparison.OrdinalIgnoreCase);
                long minAmount = isTestKey ? 50 : 1999;
                long unitAmount = (req.Amount.HasValue && req.Amount.Value >= minAmount) ? req.Amount.Value : 4999;
                long quantity = (req.Qty.HasValue && req.Qty.Value > 0) ? req.Qty.Value : 1;

                var successUrl = req.SuccessUrl ?? "http://127.0.0.1:5055/payment-success.html";
                if (!successUrl.Contains("{CHECKOUT_SESSION_ID}"))
                {
                    successUrl += (successUrl.Contains("?") ? "&" : "?") + "session_id={CHECKOUT_SESSION_ID}";
                }

                var cancelUrl = req.CancelUrl ?? "http://127.0.0.1:5055/product.html";

                var options = new SessionCreateOptions
                {
                    CustomerEmail = string.IsNullOrWhiteSpace(req.Email) ? null : req.Email.Trim(),
                    LineItems = new List<SessionLineItemOptions>
                    {
                        new SessionLineItemOptions
                        {
                            PriceData = new SessionLineItemPriceDataOptions
                            {
                                UnitAmount = unitAmount,
                                Currency = "usd",
                                ProductData = new SessionLineItemPriceDataProductDataOptions
                                {
                                    Name = "Anzee AI Desktop — Lifetime License",
                                    Description = "Machine-locked offline license for Anzee AI Desktop."
                                }
                            },
                            Quantity = quantity
                        }
                    },
                    Mode = "payment",
                    AllowPromotionCodes = true,
                    SuccessUrl = successUrl,
                    CancelUrl = cancelUrl,
                    Metadata = new Dictionary<string, string>
                    {
                        { "email", req.Email?.Trim() ?? "" },
                        { "name", req.Name?.Trim() ?? "Customer" },
                        { "qty", quantity.ToString() },
                        { "aiEnginesNos", (req.AiEnginesNos ?? 1).ToString() },
                        { "machineId", req.MachineId?.Trim() ?? "" }
                    }
                };

                var service = new SessionService();
                Session session = service.Create(options);
                return Ok(new { sessionId = session.Id, url = session.Url, checkoutUrl = session.Url });
            }
            catch (StripeException sex)
            {
                return BadRequest(new { success = false, error = sex.StripeError?.Message ?? sex.Message });
            }
            catch (Exception ex)
            {
                return BadRequest(new { success = false, error = $"Stripe session creation failed: {ex.Message}" });
            }
        }

        // ── POST /api/order/reserve-ids ───────────────────────────────
        [HttpPost("/api/order/reserve-ids")]
        public async Task<IActionResult> ReserveOrderIds()
        {
            var connStr = GetDbConnectionString();
            await using var conn = new SqlConnection(connStr);
            await conn.OpenAsync();

            string GenerateId(int length)
            {
                // Alphanumeric characters without 8, B, 1, I, 0, O
                const string chars = "2345679ACDEFGHJKLMNPQRSTUVWXYZ";
                var bytes = RandomNumberGenerator.GetBytes(length);
                return new string(bytes.Select(b => chars[b % chars.Length]).ToArray());
            }

            var tCusId = GenerateId(6);
            var tOrderId = "OR" + GenerateId(6);

            var insertCmd = new SqlCommand(
                "INSERT INTO TempCusOrder (id, TOrderId, TCusId) VALUES (@id, @TOrderId, @TCusId)", conn);
            insertCmd.Parameters.AddWithValue("@id", tOrderId);
            insertCmd.Parameters.AddWithValue("@TOrderId", tOrderId);
            insertCmd.Parameters.AddWithValue("@TCusId", tCusId);
            await insertCmd.ExecuteNonQueryAsync();

            return Ok(new { tCusId, tOrderId });
        }

        // ── POST /api/order/complete ──────────────────────────────────
        [HttpPost("/api/order/complete")]
        public async Task<IActionResult> CompleteOrder([FromBody] OrderCompleteReq req)
        {
            var connStr = GetDbConnectionString();
            await using var conn = new SqlConnection(connStr);
            await conn.OpenAsync();

            string? email = req.Email?.Trim();
            if (string.IsNullOrWhiteSpace(email))
            {
                return BadRequest(new { success = false, error = "Email is required." });
            }

            // ── PAYMENT VERIFICATION GATE ──────────────────────────────
            bool paymentVerified = false;
            var cleanSessionId = req.SessionId?.Trim();

            if (!string.IsNullOrWhiteSpace(cleanSessionId))
            {
                var stripeKey = Env("ANZEE_STRIPE_KEY");
                if (!string.IsNullOrWhiteSpace(stripeKey))
                {
                    try
                    {
                        StripeConfiguration.ApiKey = stripeKey;
                        bool isTestKey = stripeKey.StartsWith("sk_test_", StringComparison.OrdinalIgnoreCase);
                        long minAmountCents = isTestKey ? 50 : 1000;

                        if (cleanSessionId.StartsWith("pi_", StringComparison.OrdinalIgnoreCase))
                        {
                            // Verify Stripe PaymentIntent (embedded Payment Element flow)
                            var piService = new PaymentIntentService();
                            var paymentIntent = await piService.GetAsync(cleanSessionId);

                            if (paymentIntent != null &&
                                (string.Equals(paymentIntent.Status, "succeeded", StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(paymentIntent.Status, "processing", StringComparison.OrdinalIgnoreCase)))
                            {
                                // Anti-hijacking check: ensure the PaymentIntent belongs to this email
                                var piEmail = paymentIntent.ReceiptEmail;
                                if (string.IsNullOrWhiteSpace(piEmail) &&
                                    paymentIntent.Metadata != null &&
                                    paymentIntent.Metadata.TryGetValue("email", out var metaEmail))
                                {
                                    piEmail = metaEmail;
                                }

                                if (!string.IsNullOrWhiteSpace(piEmail) &&
                                    !string.Equals(piEmail.Trim(), email, StringComparison.OrdinalIgnoreCase))
                                {
                                    return BadRequest(new { success = false, error = "Stripe payment email does not match the order registration email." });
                                }

                                if (paymentIntent.Amount < minAmountCents)
                                {
                                    return BadRequest(new { success = false, error = "Payment amount does not meet the minimum license price requirement." });
                                }

                                paymentVerified = true;
                            }
                            else
                            {
                                return BadRequest(new { success = false, error = $"Stripe payment intent indicates payment was not completed (status: {paymentIntent?.Status ?? "unknown"})." });
                            }
                        }
                        else
                        {
                            // Verify Stripe Checkout Session (cs_... flow)
                            var sessionService = new SessionService();
                            var stripeSession = await sessionService.GetAsync(cleanSessionId);

                            if (stripeSession != null && string.Equals(stripeSession.PaymentStatus, "paid", StringComparison.OrdinalIgnoreCase))
                            {
                                // Anti-hijacking check: ensure the Stripe session belongs to this email
                                var sessionEmail = stripeSession.CustomerDetails?.Email;
                                if (string.IsNullOrWhiteSpace(sessionEmail) && stripeSession.Metadata != null && stripeSession.Metadata.TryGetValue("email", out var metaEmail))
                                {
                                    sessionEmail = metaEmail;
                                }

                                if (!string.IsNullOrWhiteSpace(sessionEmail) && !string.Equals(sessionEmail.Trim(), email, StringComparison.OrdinalIgnoreCase))
                                {
                                    return BadRequest(new { success = false, error = "Stripe session email does not match the order registration email." });
                                }

                                // Minimum amount validation (account for legitimate Stripe coupons/discounts, e.g. 100% promo codes)
                                long totalDiscount = stripeSession.TotalDetails?.AmountDiscount ?? 0;
                                long preDiscountAmount = (stripeSession.AmountTotal ?? 0) + totalDiscount;
                                if (preDiscountAmount < minAmountCents)
                                {
                                    return BadRequest(new { success = false, error = "Payment amount does not meet the minimum license price requirement." });
                                }

                                paymentVerified = true;
                            }
                            else
                            {
                                return BadRequest(new { success = false, error = "Stripe session indicates payment was not completed." });
                            }
                        }

                        // Anti-replay check: block a DIFFERENT email from reusing an already-redeemed payment ID.
                        // If the SAME email already has a purchase row (e.g. webhook fired first), allow idempotent completion
                        // so Customers, LicenseUsers, and RSA licenseKey are still properly saved and returned.
                        var checkReplayCmd = new SqlCommand("SELECT TOP 1 Email FROM Purchases WHERE StripeSessionId = @SessionId AND Status = 'paid'", conn);
                        checkReplayCmd.Parameters.AddWithValue("@SessionId", cleanSessionId);
                        var replayEmail = (string?)await checkReplayCmd.ExecuteScalarAsync();
                        if (!string.IsNullOrWhiteSpace(replayEmail))
                        {
                            if (!string.Equals(replayEmail.Trim(), email, StringComparison.OrdinalIgnoreCase))
                            {
                                return BadRequest(new { success = false, error = "This Stripe payment has already been redeemed for another account." });
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"[CompleteOrder Stripe Verification Error] SessionId={cleanSessionId}, Email={email}, Error={ex.Message}");
                        return BadRequest(new { success = false, error = $"Could not verify Stripe payment: {ex.Message}" });
                    }
                }
            }

            if (!paymentVerified)
            {
                // Fallback: Check if user was already confirmed 'Paid' or 'Comped' (e.g. by Webhook)
                var checkPaidCmd = new SqlCommand("SELECT TOP 1 PaymentStatus FROM LicenseUsers WHERE Email = @Email", conn);
                checkPaidCmd.Parameters.AddWithValue("@Email", email);
                var currentSts = (string?)await checkPaidCmd.ExecuteScalarAsync();
                if (!string.Equals(currentSts, "Paid", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(currentSts, "Comped", StringComparison.OrdinalIgnoreCase))
                {
                    return StatusCode(402, new { success = false, error = "Payment verification failed. A completed Stripe payment is required." });
                }
            }

            var cleanMachineId = req.MachineId?.Trim() ?? "";

            // Record purchase with StripeSessionId (Checkout Session ID or PaymentIntent ID)
            var purchaseCmd = new SqlCommand(@"
                IF NOT EXISTS (SELECT 1 FROM Purchases WHERE (Email = @Email AND @SessionId IS NULL) OR (StripeSessionId = @SessionId AND @SessionId IS NOT NULL))
                BEGIN
                    INSERT INTO Purchases (Email, PaidAt, Status, LicenseIssued, MachineId, StripeSessionId)
                    VALUES (@Email, GETUTCDATE(), 'paid', CASE WHEN @MachineId <> '' THEN 1 ELSE 0 END, NULLIF(@MachineId, ''), @SessionId)
                END
                ELSE IF @MachineId <> ''
                BEGIN
                    UPDATE Purchases
                    SET LicenseIssued = 1, MachineId = @MachineId
                    WHERE Email = @Email AND ((@SessionId IS NOT NULL AND StripeSessionId = @SessionId) OR @SessionId IS NULL)
                END", conn);
            purchaseCmd.Parameters.AddWithValue("@Email", email);
            purchaseCmd.Parameters.AddWithValue("@MachineId", cleanMachineId);
            purchaseCmd.Parameters.AddWithValue("@SessionId", (object?)cleanSessionId ?? DBNull.Value);
            await purchaseCmd.ExecuteNonQueryAsync();

            var cusId = string.IsNullOrWhiteSpace(req.TCusId)
                ? (email.Length > 50 ? email[..50] : email)
                : req.TCusId.Trim();
            var street1 = req.StreetLine1 ?? req.Street1 ?? "";
            var street2 = req.StreetLine2 ?? req.Street2 ?? "";
            var phone = req.CellPhone ?? req.Phone ?? "";
            var country = req.AddressCountry ?? req.Country ?? "";
            var state = req.State ?? "";
            var promoCode = req.PromoCode ?? "";
            var name = $"{req.FirstName} {req.LastName}".Trim();
            if (string.IsNullOrWhiteSpace(name)) name = "Valued Customer";

            try
            {
                var custCmd = new SqlCommand(@"
                    IF NOT EXISTS (SELECT 1 FROM Customers WHERE CusId = @CusId OR Email = @Email)
                    BEGIN
                        INSERT INTO Customers (CusId, Email, FName, LName, Phone, AdrsLin1, AdrsLin2, Country, ZipCode, City, Crtd, Sts)
                        VALUES (@CusId, @Email, @FName, @LName, @Phone, @AdrsLin1, @AdrsLin2, @Country, @ZipCode, @City, GETUTCDATE(), 'Active')
                    END
                    ELSE
                    BEGIN
                        UPDATE Customers SET
                            CusId = CASE WHEN @CusId <> '' THEN @CusId ELSE CusId END,
                            FName = CASE WHEN @FName <> '' THEN @FName ELSE FName END,
                            LName = CASE WHEN @LName <> '' THEN @LName ELSE LName END,
                            Phone = CASE WHEN @Phone <> '' THEN @Phone ELSE Phone END,
                            AdrsLin1 = CASE WHEN @AdrsLin1 <> '' THEN @AdrsLin1 ELSE AdrsLin1 END,
                            AdrsLin2 = CASE WHEN @AdrsLin2 <> '' THEN @AdrsLin2 ELSE AdrsLin2 END,
                            Country = CASE WHEN @Country <> '' THEN @Country ELSE Country END,
                            ZipCode = CASE WHEN @ZipCode <> '' THEN @ZipCode ELSE ZipCode END,
                            City = CASE WHEN @City <> '' THEN @City ELSE City END
                        WHERE Email = @Email OR CusId = @CusId
                    END", conn);
                custCmd.Parameters.AddWithValue("@CusId", cusId);
                custCmd.Parameters.AddWithValue("@Email", email);
                custCmd.Parameters.AddWithValue("@FName", req.FirstName ?? "");
                custCmd.Parameters.AddWithValue("@LName", req.LastName ?? "");
                custCmd.Parameters.AddWithValue("@Phone", phone);
                custCmd.Parameters.AddWithValue("@AdrsLin1", street1);
                custCmd.Parameters.AddWithValue("@AdrsLin2", street2);
                custCmd.Parameters.AddWithValue("@Country", country);
                custCmd.Parameters.AddWithValue("@ZipCode", req.PostalCode ?? "");
                custCmd.Parameters.AddWithValue("@City", req.City ?? "");
                await custCmd.ExecuteNonQueryAsync();
            }
            catch (Exception custEx)
            {
                Console.WriteLine($"[CompleteOrder Customers Upsert Warning] {custEx.Message}");
            }

            if (!string.IsNullOrWhiteSpace(req.TOrderId))
            {
                try
                {
                    var orderIdClean = req.TOrderId.Trim();
                    var cusOrderCmd = new SqlCommand(@"
                        IF NOT EXISTS (SELECT 1 FROM CusOrder WHERE OrderId = @OrderId)
                        BEGIN
                            INSERT INTO CusOrder (id, CusId, OrderId)
                            VALUES (@Id, @CusId, @OrderId)
                        END", conn);
                    cusOrderCmd.Parameters.AddWithValue("@Id", orderIdClean);
                    cusOrderCmd.Parameters.AddWithValue("@CusId", cusId);
                    cusOrderCmd.Parameters.AddWithValue("@OrderId", orderIdClean);
                    await cusOrderCmd.ExecuteNonQueryAsync();
                }
                catch (Exception orderEx)
                {
                    Console.WriteLine($"[CompleteOrder CusOrder Insert Warning] {orderEx.Message}");
                }
            }

            // Generate Unlock Key & Update LicenseUsers
            if (!string.IsNullOrWhiteSpace(email))
            {
                var unlockKey = GenerateUnlockKey();
                var unlockKeyHash = HashUnlockKey(unlockKey);

                var updateCmd = new SqlCommand(@"
                    IF EXISTS (SELECT 1 FROM LicenseUsers WHERE Email = @Email)
                    BEGIN
                        UPDATE LicenseUsers SET 
                            CusId = @CusId, 
                            Name = @Name,
                            UnlockKey = @Hash, 
                            PaymentStatus = 'Paid', 
                            IsLicensed = 1,
                            ActivatedAt = GETUTCDATE(),
                            EncryptedProcId = CASE WHEN @MachineId <> '' THEN @MachineId ELSE EncryptedProcId END,
                            UnlockKeyCreatedAt = GETUTCDATE(),
                            street1 = @Street1,
                            street2 = @Street2,
                            city = @City,
                            State = @State,
                            Country = @Country,
                            PostalCode = @PostalCode,
                            ContactNum = @Phone,
                            PromoCode = @PromoCode,
                            OS = @OS,
                            AIEngines = @AiEngines,
                            Quantity = @Quantity
                        WHERE Email = @Email
                    END
                    ELSE
                    BEGIN
                        INSERT INTO LicenseUsers (
                            CusId, Name, Email, EncryptedProcId, ContactNum, UnlockKey, PaymentStatus, 
                            IsLicensed, CreatedAt, ActivatedAt, UnlockKeyCreatedAt, street1, street2, city, State, Country, 
                            PostalCode, PromoCode, OS, AIEngines, Quantity, Product, ProductVersion
                        )
                        VALUES (
                            @CusId, @Name, @Email, @MachineId, @Phone, @Hash, 'Paid', 
                            1, GETUTCDATE(), GETUTCDATE(), GETUTCDATE(), @Street1, @Street2, @City, @State, @Country, 
                            @PostalCode, @PromoCode, @OS, @AiEngines, @Quantity, 'Anzee AI Desktop', '1.0'
                        )
                    END", conn);
                updateCmd.Parameters.AddWithValue("@CusId", cusId);
                updateCmd.Parameters.AddWithValue("@MachineId", cleanMachineId);
                updateCmd.Parameters.AddWithValue("@Hash", unlockKeyHash);
                updateCmd.Parameters.AddWithValue("@Email", email);
                updateCmd.Parameters.AddWithValue("@Name", name);
                updateCmd.Parameters.AddWithValue("@Phone", phone);
                updateCmd.Parameters.AddWithValue("@Street1", street1);
                updateCmd.Parameters.AddWithValue("@Street2", street2);
                updateCmd.Parameters.AddWithValue("@City", req.City ?? "");
                updateCmd.Parameters.AddWithValue("@State", state);
                updateCmd.Parameters.AddWithValue("@Country", country);
                updateCmd.Parameters.AddWithValue("@PostalCode", req.PostalCode ?? "");
                updateCmd.Parameters.AddWithValue("@PromoCode", promoCode);
                updateCmd.Parameters.AddWithValue("@OS", req.OperatingSystem ?? "Windows");
                updateCmd.Parameters.AddWithValue("@AiEngines", req.AiEnginesNos ?? 1);
                updateCmd.Parameters.AddWithValue("@Quantity", req.QuantityOrdered ?? 1);
                await updateCmd.ExecuteNonQueryAsync();

                // Generate RSA Digital License Signature for Auto-Activation
                string? licenseKey = null;
                if (!string.IsNullOrWhiteSpace(cleanMachineId))
                {
                    try
                    {
                        string privateKeyPem = Env("ANZEE_RSA_PRIVATE_KEY");
                        if (!string.IsNullOrWhiteSpace(privateKeyPem))
                        {
                            using var rsa = GetRsaPrivateKey(privateKeyPem);
                            var licenseData = $"{email}|{cleanMachineId}";
                            var dataBytes = Encoding.UTF8.GetBytes(licenseData);
                            var signatureBytes = rsa.SignData(dataBytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                            var base64Sig = Convert.ToBase64String(signatureBytes);
                            licenseKey = $"{licenseData}|{base64Sig}";
                        }
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"[CompleteOrder RSA Auto-Activate Warning] {ex.Message}");
                    }
                }

                var clearCmd = new SqlCommand("DELETE FROM TempCusOrder WHERE TCusId = @TCusId OR TOrderId = @TOrderId", conn);
                clearCmd.Parameters.AddWithValue("@TCusId", req.TCusId ?? "");
                clearCmd.Parameters.AddWithValue("@TOrderId", req.TOrderId ?? "");
                await clearCmd.ExecuteNonQueryAsync();

                return Ok(new 
                { 
                    success = true, 
                    licenseKey = licenseKey,
                    redirect = "/",
                    message = "Order completed and license activated successfully." 
                });
            }

            return Ok(new { success = true, redirect = "/", message = "Order completed." });
        }

        // ── GET /api/license/us-states-tax ───────────────────────────
        [HttpGet("us-states-tax")]
        public async Task<IActionResult> GetTax([FromQuery] string us_state)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(us_state))
                {
                    return BadRequest(new
                    {
                        available = false,
                        error = "us_state is required."
                    });
                }

                string stateCode = us_state.Trim().ToUpperInvariant();

                await using var conn = new SqlConnection(GetDbConnectionString());
                await conn.OpenAsync();

                const string sql = @"
                    SELECT AverageTaxRate
                    FROM USStateTaxRates
                    WHERE StateCode = @StateCode";

                await using var cmd = new SqlCommand(sql, conn);
                cmd.Parameters.Add("@StateCode", SqlDbType.VarChar, 2).Value = stateCode;

                object? result = await cmd.ExecuteScalarAsync();

                // 0.000000 is a valid tax rate, so only NULL means not found
                if (result == null || result == DBNull.Value)
                {
                    return NotFound(new
                    {
                        available = false,
                        us_state = stateCode,
                        error = $"Tax rate not found for state {stateCode}."
                    });
                }

                decimal taxRate = Convert.ToDecimal(result);

                return Ok(new
                {
                    available = true,
                    us_state = stateCode,
                    taxRate = taxRate
                });
            }
            catch (SqlException ex)
            {
                return StatusCode(500, new
                {
                    available = false,
                    error = "Database error while retrieving the US state tax rate.",
                    details = ex.Message,
                    number = ex.Number
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    available = false,
                    error = "Unexpected error while retrieving the US state tax rate.",
                    details = ex.Message
                });
            }
        }

        // ── GET /api/license/item ─────────────────────────────────────
        [HttpGet("item")]
        public async Task<IActionResult> GetItem([FromQuery] int id)
        {
            try
            {
                if (id <= 0)
                {
                    return BadRequest(new
                    {
                        available = false,
                        error = "id is required and must be greater than 0."
                    });
                }

                await using var conn = new SqlConnection(GetDbConnectionString());
                await conn.OpenAsync();

                await using var cmd = new SqlCommand("GetItemById", conn);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.Add("@ID", SqlDbType.Int).Value = id;

                await using var reader = await cmd.ExecuteReaderAsync();

                if (!await reader.ReadAsync())
                {
                    return NotFound(new
                    {
                        available = false,
                        id = id,
                        error = $"Item not found for ID {id}."
                    });
                }

                int itemId = reader.GetInt32(reader.GetOrdinal("Id"));
                string description = reader["Description"]?.ToString() ?? "";
                decimal price = reader.IsDBNull(reader.GetOrdinal("Price"))
                    ? 0
                    : Convert.ToDecimal(reader["Price"]);

                return Ok(new
                {
                    available = true,
                    id = itemId,
                    description = description,
                    price = price
                });
            }
            catch (SqlException ex)
            {
                return StatusCode(500, new
                {
                    available = false,
                    error = "Database error while retrieving the item.",
                    details = ex.Message,
                    number = ex.Number
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    available = false,
                    error = "Unexpected error while retrieving the item.",
                    details = ex.Message
                });
            }
        }

        // ── Helper methods ─────────────────────────────────────────────
        private static RSA GetRsaPrivateKey(string pemString)
        {
            var rsa = RSA.Create();

            if (string.IsNullOrWhiteSpace(pemString))
                return rsa;

            pemString = pemString.Replace("\r", "").Replace("\"", "").Trim();
            if (pemString.Contains("\\n"))
            {
                pemString = pemString.Replace("\\n", "\n");
            }

            // Reconstruct multiline PEM if spaces flattened the newlines
            if (!pemString.Contains("\n") && pemString.Contains("-----BEGIN"))
            {
                var header = "-----BEGIN RSA PRIVATE KEY-----";
                var footer = "-----END RSA PRIVATE KEY-----";

                if (!pemString.Contains(header)) header = "-----BEGIN PRIVATE KEY-----";
                if (!pemString.Contains(footer)) footer = "-----END PRIVATE KEY-----";

                var body = pemString.Replace(header, "").Replace(footer, "").Replace(" ", "").Trim();

                var sb = new StringBuilder();
                sb.AppendLine(header);
                for (int i = 0; i < body.Length; i += 64)
                {
                    sb.AppendLine(body.Substring(i, Math.Min(64, body.Length - i)));
                }
                sb.AppendLine(footer);
                pemString = sb.ToString();
            }

            try
            {
                rsa.ImportFromPem(pemString);
                return rsa;
            }
            catch
            {
                var cleanBase64 = pemString
                    .Replace("-----BEGIN RSA PRIVATE KEY-----", "")
                    .Replace("-----END RSA PRIVATE KEY-----", "")
                    .Replace("-----BEGIN PRIVATE KEY-----", "")
                    .Replace("-----END PRIVATE KEY-----", "")
                    .Replace("\n", "").Replace("\r", "").Replace(" ", "").Trim();

                var keyBytes = Convert.FromBase64String(cleanBase64);
                try
                {
                    rsa.ImportRSAPrivateKey(keyBytes, out _);
                    return rsa;
                }
                catch
                {
                    rsa.ImportPkcs8PrivateKey(keyBytes, out _);
                    return rsa;
                }
            }
        }

        public static string GenerateUnlockKey()
        {
            var bytes = RandomNumberGenerator.GetBytes(12);
            var sb = new StringBuilder();
            for (int i = 0; i < 24; i++)
            {
                if (i > 0 && i % 6 == 0) sb.Append('-');
                byte b = bytes[i / 2];
                sb.Append("ABCDEFGHJKLMNPQRSTUVWXYZ23456789"[b % 32]);
            }
            return sb.ToString();
        }

        public static string HashUnlockKey(string rawKey)
        {
            var clean = rawKey.Replace("-", "").Trim().ToUpperInvariant();
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(clean));
            return Convert.ToHexString(hash);
        }

        public static async Task SendEmailAsync(string toEmail, string toName, string unlockKey)
        {
            var smtpHost = Env("ANZEE_SMTP_HOST");
            var smtpUser = Env("ANZEE_SMTP_USER");
            var smtpPass = Env("ANZEE_SMTP_KEY");
            var smtpFrom = Env("ANZEE_SMTP_FROM");
            if (string.IsNullOrWhiteSpace(smtpFrom)) smtpFrom = "maasaws1@gmail.com";

            var message = new MimeMessage();
            message.From.Add(new MailboxAddress("Anzee AI Desktop", smtpFrom));
            message.To.Add(new MailboxAddress(string.IsNullOrWhiteSpace(toName) ? "Valued Customer" : toName, toEmail));
            message.Subject = "Your Anzee AI Desktop Order Confirmation & License Receipt";

            message.Body = new TextPart("html")
            {
                Text = $@"
                <div style='font-family:Arial,sans-serif;padding:20px;max-width:500px;background:#f9fafb;border-radius:10px;'>
                  <h2 style='color:#061d3c;'>Anzee AI Desktop Order Confirmation</h2>
                  <p>Thank you for your order! Your Anzee AI Desktop workspace has been automatically activated on your machine.</p>
                  <div style='background:#ffffff;padding:15px;border-radius:8px;text-align:center;border:1px solid #e5e7eb;margin:20px 0;'>
                    <p style='font-size:12px;color:#6b7280;margin:0 0 6px;'>License Reference / Recovery Key:</p>
                    <span style='font-size:22px;font-weight:bold;letter-spacing:2px;color:#2563eb;'>{unlockKey}</span>
                  </div>
                  <p style='font-size:12px;color:#6b7280;'>This key is kept for your records and purchase reference. Your desktop app is ready to use immediately.</p>
                </div>"
            };

            using var client = new SmtpClient();
            await client.ConnectAsync(smtpHost, 587, SecureSocketOptions.Auto);
            await client.AuthenticateAsync(smtpUser, smtpPass);
            await client.SendAsync(message);
            await client.DisconnectAsync(true);
        }

        public static async Task SendOtpEmailAsync(string toEmail, string otpCode)
        {
            var smtpHost = Env("ANZEE_SMTP_HOST");
            var smtpUser = Env("ANZEE_SMTP_USER");
            var smtpPass = Env("ANZEE_SMTP_KEY");
            var smtpFrom = Env("ANZEE_SMTP_FROM");
            if (string.IsNullOrWhiteSpace(smtpFrom)) smtpFrom = "maasaws1@gmail.com";

            if (string.IsNullOrWhiteSpace(smtpHost) || string.IsNullOrWhiteSpace(smtpUser) || string.IsNullOrWhiteSpace(smtpPass))
            {
                Console.WriteLine($"[SMTP Notice] SMTP not fully configured. Development OTP for {toEmail}: {otpCode}");
                return;
            }

            var message = new MimeMessage();
            message.From.Add(new MailboxAddress("Anzee", smtpFrom));
            message.To.Add(new MailboxAddress(toEmail, toEmail));
            message.Subject = $"{otpCode} is your Anzee authentication code";
            message.Headers.Add("X-Auto-Response-Suppress", "All");
            message.Headers.Add("Auto-Submitted", "auto-generated");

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
                Please press on the camera to copy the authentication code to your clipboard, and go back to the screen you came from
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

            var builder = new BodyBuilder
            {
                TextBody = plainText,
                HtmlBody = htmlBody
            };
            message.Body = builder.ToMessageBody();

            using var client = new SmtpClient();
            await client.ConnectAsync(smtpHost, 587, SecureSocketOptions.Auto);
            await client.AuthenticateAsync(smtpUser, smtpPass);
            await client.SendAsync(message);
            await client.DisconnectAsync(true);
        }
    }

    public class CustomerDetailsResult
    {
        public bool UserFound { get; set; }
        public bool IsPaid { get; set; }
        public string? CusId { get; set; }
        public string? Name { get; set; }
        public string? FirstName { get; set; }
        public string? LastName { get; set; }
        public string? ContactNum { get; set; }
        public string? Street1 { get; set; }
        public string? Street2 { get; set; }
        public string? City { get; set; }
        public string? Country { get; set; }
        public string? PostalCode { get; set; }

        public object? UserObj => UserFound ? new
        {
            cusId = CusId,
            name = Name,
            firstName = FirstName,
            lastName = LastName,
            contactNum = ContactNum,
            street1 = Street1,
            street2 = Street2,
            city = City,
            country = Country,
            postalCode = PostalCode
        } : null;
    }

    public record SendOtpReq(string Email);
    public record VerifyOtpReq(string Email, string Otp, string? MachineId = null);
    public record RegisterReq(string Name, string Email, string? ContactNum);
    public record ActivateReq(string UnlockKey, string MachineId);
    public record ResendKeyReq(string Email);
    public record StripeSessionReq(string? Email, string? Name, string? SuccessUrl, string? CancelUrl, int? Amount = null, int? Qty = null, int? AiEnginesNos = null, string? MachineId = null);
    public record PaymentIntentReq(int? Amount, string? Email, string? Name = "Customer", int? Qty = 1, int? AiEnginesNos = 1, string? MachineId = null, string? PostalCode = null, string? AccountNumber = null);
    public record OrderCompleteReq(
        string? TCusId,
        string? TOrderId,
        string? Email,
        string? FirstName,
        string? LastName,
        string? CellPhone,
        string? Phone,
        string? StreetLine1,
        string? Street1,
        string? StreetLine2,
        string? Street2,
        string? AddressCountry,
        string? Country,
        string? PostalCode,
        string? City,
        string? OperatingSystem,
        int? AiEnginesNos,
        int? QuantityOrdered,
        string? SessionId = null,
        string? MachineId = null,
        string? PromoCode = null,
        string? State = null
    );
}
