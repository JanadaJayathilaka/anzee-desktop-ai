using Dapper;
using Microsoft.Data.Sqlite;
using LocalPrivateAIChat.Database;
using LocalPrivateAIChat.Entities;


namespace LocalPrivateAIChat.Database;

public class LocalLicenseRepository
{
    private readonly ChatDatabase _database;

    public LocalLicenseRepository(ChatDatabase database)
    {
        _database = database;
    }

    public async Task InsertUserAsync(LicenseUser user)
    {
        using var connection = _database.OpenConnection();

        await connection.ExecuteAsync(
        @"INSERT INTO LicenseUsers
        (
            CusId,
            Name,
            Email,
            EncryptedProcId,
            UnlockKey,
            IsLicensed,
            PaymentStatus,
            CreatedAt,
            ActivatedAt,
            UnlockKeyCreatedAt,
            PostalCode,
            ContactNum,
            Country,
            PromoCode,
            OS,
            AIEngines,
            Company,
            Street1,
            Street2,
            City,
            Quantity
        )

        VALUES
        (
            @CusId,
            @Name,
            @Email,
            @EncryptedProcId,
            @UnlockKeyHash,
            @IsLicensed,
            @PaymentStatus,
            @CreatedAt,
            @ActivatedAt,
            @UnlockKeyCreatedAt,
            @PostalCode,
            @ContactNum,
            @Country,
            @PromoCode,
            @OS,
            @AIEngines,
            @Company,
            @Street1,
            @Street2,
            @City,
            @Quantity
        );",
        user);
    }

public async Task<string?> GetEncryptedProcIdAsync()
{
    using var connection = _database.OpenConnection();

    return await connection.QueryFirstOrDefaultAsync<string>(
        @"SELECT EncryptedProcId
          FROM LicenseUsers
          WHERE EncryptedProcId IS NOT NULL
          LIMIT 1");
}
}