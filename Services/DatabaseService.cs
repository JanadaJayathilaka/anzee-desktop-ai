// ============================================================
// Services/DatabaseService.cs
// All MSSQL operations for the licensing system via Dapper.
// ============================================================

using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;

/// <summary>
/// Provides all database operations for the licensing system.
/// Uses Dapper over Microsoft.Data.SqlClient for async MSSQL access.
/// Connection string is read from the "LicenseDb" config key.
/// </summary>
public sealed class DatabaseService
{
    private readonly string _connectionString;
    private readonly ILogger<DatabaseService> _logger;

    /// <summary>
    /// Initialises the service and resolves the "LicenseDb" connection string.
    /// </summary>
    public DatabaseService(IConfiguration configuration, ILogger<DatabaseService> logger)
    {
        _connectionString = configuration["LicenseDb"]
            ?? throw new InvalidOperationException(
                "LicenseDb connection string is not configured in appsettings.json.");
        _logger = logger;
    }

    private IDbConnection CreateConnection() =>
        new SqlConnection(_connectionString);

    // ------------------------------------------------------------------
    // LicenseUsers
    // ------------------------------------------------------------------

    /// <summary>
    /// Finds a <see cref="LicenseUser"/> matching email and plain processor ID.
    /// Returns <c>null</c> if no matching record exists.
    /// </summary>
    public async Task<LicenseUser?> FindUserAsync(string email, string plainProcId)
    {
        try
        {
            using var conn = CreateConnection();
            var users = await conn.QueryAsync<LicenseUser>(
                @"SELECT Id, CusId, Name, Email, EncryptedProcId, UnlockKey AS UnlockKeyHash,
                         IsLicensed, PaymentStatus, CreatedAt, ActivatedAt, UnlockKeyCreatedAt,
                         PostalCode, ContactNum, Country, PromoCode, OS, AIEngines,
                         Company, street1, street2, city, Quantity
                  FROM   LicenseUsers
                  WHERE  Email = @Email",
                new { Email = email });

            foreach (var user in users)
            {
                try
                {
                    var decrypted = CryptoService.Decrypt(user.EncryptedProcId);
                    if (string.Equals(decrypted, plainProcId, StringComparison.OrdinalIgnoreCase))
                    {
                        return user;
                    }
                }
                catch
                {
                    // Ignore decryption failures for corrupt database values
                }
            }

            return null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error finding user by email and plain proc ID.");
            throw;
        }
    }

    /// <summary>
    /// Finds a <see cref="LicenseUser"/> whose stored key hash matches
    /// the SHA-256 hash of the supplied unlock key.
    /// Returns <c>null</c> if not found.
    /// </summary>
    public async Task<LicenseUser?> FindUserByUnlockKeyHashAsync(string unlockKeyHash)
    {
        try
        {
            using var conn = CreateConnection();
            return await conn.QueryFirstOrDefaultAsync<LicenseUser>(
                @"SELECT Id, CusId, Name, Email, EncryptedProcId, UnlockKey AS UnlockKeyHash,
                         IsLicensed, PaymentStatus, CreatedAt, ActivatedAt, UnlockKeyCreatedAt,
                         PostalCode, ContactNum, Country, PromoCode, OS, AIEngines,
                         Company, street1, street2, city, Quantity
                  FROM   LicenseUsers
                  WHERE  UnlockKey = @UnlockKeyHash",
                new { UnlockKeyHash = unlockKeyHash });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error finding user by unlock key hash.");
            throw;
        }
    }

    /// <summary>
    /// Inserts a new <see cref="LicenseUser"/> row and returns the new identity ID.
    /// </summary>
    public async Task<int> InsertUserAsync(LicenseUser user)
    {
        try
        {
            using var conn = CreateConnection();
            return await conn.ExecuteScalarAsync<int>(
                @"INSERT INTO LicenseUsers
                    (CusId, Name, Email, EncryptedProcId, UnlockKey,
                     IsLicensed, PaymentStatus, CreatedAt, ActivatedAt, UnlockKeyCreatedAt,
                     PostalCode, ContactNum, Country, PromoCode, OS, AIEngines,
                     Company, street1, street2, city, Quantity)
                  VALUES
                    (@CusId, @Name, @Email, @EncryptedProcId, @UnlockKeyHash,
                     @IsLicensed, @PaymentStatus, GETUTCDATE(), @ActivatedAt, GETUTCDATE(),
                     @PostalCode, @ContactNum, @Country, @PromoCode, @OS, @AIEngines,
                     @Company, @Street1, @Street2, @City, @Quantity);
                  SELECT CAST(SCOPE_IDENTITY() AS INT);",
                new
                {
                    CusId = user.CusId ?? "PENDING",
                    user.Name,
                    user.Email,
                    user.EncryptedProcId,
                    user.UnlockKeyHash,
                    user.IsLicensed,
                    user.PaymentStatus,
                    user.ActivatedAt,
                    user.PostalCode,
                    user.ContactNum,
                    user.Country,
                    user.PromoCode,
                    user.OS,
                    user.AIEngines,
                    user.Company,
                    user.Street1,
                    user.Street2,
                    user.City,
                    user.Quantity
                });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error inserting new license user.");
            throw;
        }
    }

    /// <summary>Updates the <c>PaymentStatus</c> column for the given user.</summary>
    public async Task SetPaymentStatusAsync(int userId, string status)
    {
        try
        {
            using var conn = CreateConnection();
            await conn.ExecuteAsync(
                "UPDATE LicenseUsers SET PaymentStatus = @Status WHERE Id = @Id",
                new { Status = status, Id = userId });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating payment status for user {UserId}.", userId);
            throw;
        }
    }

    /// <summary>
    /// Marks a user as fully licensed: sets <c>IsLicensed = 1</c>
    /// and records <c>ActivatedAt = GETUTCDATE()</c>.
    /// </summary>
    public async Task SetLicensedAsync(int userId)
    {
        try
        {
            using var conn = CreateConnection();
            await conn.ExecuteAsync(
                @"UPDATE LicenseUsers
                  SET    IsLicensed  = 1,
                         ActivatedAt = GETUTCDATE()
                  WHERE  Id = @Id",
                new { Id = userId });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error marking user {UserId} as licensed.", userId);
            throw;
        }
    }

    // ------------------------------------------------------------------
    // Payments
    // ------------------------------------------------------------------

    /// <summary>
    /// Inserts a new payment record and returns the new identity payment ID.
    /// </summary>
    public async Task<int> InsertPaymentAsync(Payment payment)
    {
        try
        {
            using var conn = CreateConnection();
            return await conn.ExecuteScalarAsync<int>(
                @"INSERT INTO Payments
                    (UserId, Amount, Currency, CardHolderName, CardLast4,
                     Status, AttemptedAt)
                  VALUES
                    (@UserId, @Amount, @Currency, @CardHolderName, @CardLast4,
                     'Pending', GETUTCDATE());
                  SELECT CAST(SCOPE_IDENTITY() AS INT);",
                new
                {
                    payment.UserId,
                    payment.Amount,
                    payment.Currency,
                    payment.CardHolderName,
                    payment.CardLast4
                });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error inserting payment for user {UserId}.", payment.UserId);
            throw;
        }
    }

    /// <summary>
    /// Updates the status of a payment and, if successful, sets <c>CompletedAt</c>.
    /// </summary>
    public async Task UpdatePaymentStatusAsync(int paymentId, string status)
    {
        try
        {
            using var conn = CreateConnection();
            await conn.ExecuteAsync(
                @"UPDATE Payments
                  SET    Status      = @Status,
                         CompletedAt = CASE WHEN @Status = 'Success' THEN GETUTCDATE() ELSE CompletedAt END
                  WHERE  Id = @Id",
                new { Status = status, Id = paymentId });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating payment status for payment {PaymentId}.", paymentId);
            throw;
        }
    }


public async Task<string?> GetCustomerIdAsync(string encryptedProcId)
{
    using var conn = new SqlConnection(_connectionString);

    return await conn.QueryFirstOrDefaultAsync<string>(
        @"SELECT CusId
          FROM LicenseUsers
          WHERE EncryptedProcId = @EncryptedProcId",
        new
        {
            EncryptedProcId = encryptedProcId
        });
}


}
