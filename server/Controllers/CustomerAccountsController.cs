using System.Net.Mail;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace AnzeeBackendAPI.Controllers
{
    [ApiController]
    [Route("api/customer-accounts")]
    public class CustomerAccountsController : ControllerBase
    {
        [HttpGet("current")]
        public async Task<IActionResult> GetCurrentCustomerAccount([FromQuery] string? email, [FromQuery] string? accountNumber)
        {
            var cleanEmail = (email ?? string.Empty).Trim();
            var cleanAccountNumber = (accountNumber ?? string.Empty).Trim();

            if (string.IsNullOrWhiteSpace(cleanEmail) && string.IsNullOrWhiteSpace(cleanAccountNumber))
            {
                return Ok(new { success = true, exists = false, accounts = Array.Empty<object>() });
            }

            var connStr = LicenseController.GetDbConnectionString();
            if (string.IsNullOrWhiteSpace(connStr))
                return StatusCode(500, new { success = false, error = "Database connection is not configured." });

            try
            {
                await using var conn = new SqlConnection(connStr);
                await conn.OpenAsync();

                var hasRegionColumn = await HasColumnAsync(conn, "CustomerAccounts", "Region");
                var hasLicenseUserIdColumn = await HasColumnAsync(conn, "CustomerAccounts", "LicenseUserId");
                var hasWalletsTable = await HasTableAsync(conn, "CustomerWallets");
                var hasAddressParts = await HasColumnAsync(conn, "CustomerAccounts", "Country");
                var selectRegion = hasRegionColumn ? "ca.Region" : "CAST(NULL AS NVARCHAR(100)) AS Region";
                var selectLicenseUserId = hasLicenseUserIdColumn ? "ca.LicenseUserId" : "CAST(NULL AS INT) AS LicenseUserId";
                var joinWallets = hasWalletsTable ? "LEFT JOIN dbo.CustomerWallets cw ON cw.CustomerAccountId = ca.Id" : "";
                var selectBalance = hasWalletsTable ? "ISNULL(cw.Balance, CAST(0.00 AS DECIMAL(18,2))) AS WalletBalance" : "CAST(0.00 AS DECIMAL(18,2)) AS WalletBalance";
                var selectAddressParts = hasAddressParts
                    ? "ca.Country, ca.PostalCode, ca.State, ca.Street1, ca.Street2, ca.City"
                    : "CAST(NULL AS NVARCHAR(100)) AS Country, CAST(NULL AS NVARCHAR(20)) AS PostalCode, CAST(NULL AS NVARCHAR(100)) AS State, CAST(NULL AS NVARCHAR(150)) AS Street1, CAST(NULL AS NVARCHAR(150)) AS Street2, CAST(NULL AS NVARCHAR(100)) AS City";

                int? licenseUserId = null;
                if (!string.IsNullOrWhiteSpace(cleanEmail))
                {
                    licenseUserId = await FindLicenseUserIdByEmailAsync(conn, cleanEmail);
                }

                await using var cmd = new SqlCommand();
                cmd.Connection = conn;

                string whereClause;
                if (licenseUserId.HasValue && hasLicenseUserIdColumn)
                {
                    whereClause = "(ca.LicenseUserId = @LicenseUserId OR LOWER(ca.Email) = LOWER(@Email))";
                    cmd.Parameters.AddWithValue("@LicenseUserId", licenseUserId.Value);
                    cmd.Parameters.AddWithValue("@Email", cleanEmail);
                }
                else if (!string.IsNullOrWhiteSpace(cleanEmail))
                {
                    whereClause = "LOWER(ca.Email) = LOWER(@Email)";
                    cmd.Parameters.AddWithValue("@Email", cleanEmail);
                }
                else
                {
                    whereClause = "ca.AccountNumber = @AccountNumber";
                    cmd.Parameters.AddWithValue("@AccountNumber", cleanAccountNumber);
                }

                cmd.CommandText = $@"
                    SELECT ca.Id, ca.AccountNumber, ca.CustomerName, ca.CompanyName, ca.Email, ca.Phone,
                           ca.AccountType, ca.Industry, {selectRegion}, ca.Address, ca.Notes, ca.CreatedAt, {selectLicenseUserId}, {selectBalance},
                           {selectAddressParts}
                    FROM dbo.CustomerAccounts ca
                    {joinWallets}
                    WHERE {whereClause}
                    ORDER BY ca.CreatedAt DESC, ca.Id DESC";

                var accounts = new List<object>();
                await using var reader = await cmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    accounts.Add(new
                    {
                        id = reader.GetInt32(0),
                        accountNumber = reader.GetString(1),
                        customerName = reader.GetString(2),
                        companyName = reader.GetString(3),
                        email = reader.GetString(4),
                        phone = reader.IsDBNull(5) ? null : reader.GetString(5),
                        accountType = reader.GetString(6),
                        industry = reader.IsDBNull(7) ? null : reader.GetString(7),
                        region = reader.IsDBNull(8) ? null : reader.GetString(8),
                        address = reader.IsDBNull(9) ? null : reader.GetString(9),
                        notes = reader.IsDBNull(10) ? null : reader.GetString(10),
                        createdAt = reader.GetDateTime(11),
                        licenseUserId = reader.IsDBNull(12) ? (int?)null : reader.GetInt32(12),
                        walletBalance = reader.GetDecimal(13),
                        country = reader.IsDBNull(14) ? null : reader.GetString(14),
                        postalCode = reader.IsDBNull(15) ? null : reader.GetString(15),
                        state = reader.IsDBNull(16) ? null : reader.GetString(16),
                        street1 = reader.IsDBNull(17) ? null : reader.GetString(17),
                        street2 = reader.IsDBNull(18) ? null : reader.GetString(18),
                        city = reader.IsDBNull(19) ? null : reader.GetString(19)
                    });
                }

                return Ok(new
                {
                    success = true,
                    exists = accounts.Count > 0,
                    accounts,
                    account = accounts.FirstOrDefault()
                });
            }
            catch (SqlException ex)
            {
                Console.WriteLine($"[CustomerAccounts] SQL Error ({ex.Number}): {ex.Message}");
                return StatusCode(500, new { success = false, error = "Failed to load customer account from the database." });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[CustomerAccounts] Unexpected Error: {ex.Message}");
                return StatusCode(500, new { success = false, error = "An unexpected error occurred while loading the customer account." });
            }
        }

        [HttpPost]
        public async Task<IActionResult> CreateCustomerAccount([FromBody] CreateCustomerAccountReq? req)
        {
            if (req == null)
                return BadRequest(new { success = false, error = "Request body is required." });

            var customerName = (req.CustomerName ?? string.Empty).Trim();
            var companyName = (req.CompanyName ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(customerName))
                customerName = companyName;
            var email = (req.Email ?? string.Empty).Trim();
            var phone = (req.Phone ?? string.Empty).Trim();
            var accountType = string.IsNullOrWhiteSpace(req.AccountType) ? "Standard" : req.AccountType.Trim();
            var industry = (req.Industry ?? string.Empty).Trim();
            var region = (req.Region ?? string.Empty).Trim();
            var country = (req.Country ?? string.Empty).Trim();
            var postalCode = (req.PostalCode ?? string.Empty).Trim();
            var state = (req.State ?? string.Empty).Trim();
            var street1 = (req.Street1 ?? string.Empty).Trim();
            var street2 = (req.Street2 ?? string.Empty).Trim();
            var city = (req.City ?? string.Empty).Trim();
            var address = (req.Address ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(address))
            {
                address = string.Join(", ", new[] { street1, street2, city, state, postalCode, country }
                    .Where(s => !string.IsNullOrWhiteSpace(s)));
            }
            var notes = (req.Notes ?? string.Empty).Trim();
            var ownerEmail = (req.OwnerEmail ?? string.Empty).Trim();

            var validationError = ValidateRequest(customerName, companyName, email, phone, accountType, industry, address);
            if (validationError != null)
                return BadRequest(new { success = false, error = validationError });

            var connStr = LicenseController.GetDbConnectionString();
            if (string.IsNullOrWhiteSpace(connStr))
                return StatusCode(500, new { success = false, error = "Database connection is not configured." });

            try
            {
                await using var conn = new SqlConnection(connStr);
                await conn.OpenAsync();

                var hasRegionColumn = await HasColumnAsync(conn, "CustomerAccounts", "Region");
                var hasLicenseUserIdColumn = await HasColumnAsync(conn, "CustomerAccounts", "LicenseUserId");
                var hasAddressParts = await HasColumnAsync(conn, "CustomerAccounts", "Country");

                int? licenseUserId = null;
                if (hasLicenseUserIdColumn)
                {
                    var lookupEmail = !string.IsNullOrWhiteSpace(ownerEmail) ? ownerEmail : email;
                    licenseUserId = await FindLicenseUserIdByEmailAsync(conn, lookupEmail);
                }

                var effectiveNotes = notes;
                if (!hasRegionColumn && !hasAddressParts && !string.IsNullOrWhiteSpace(region))
                {
                    effectiveNotes = string.IsNullOrWhiteSpace(effectiveNotes)
                        ? $"Region: {region}"
                        : $"{effectiveNotes}\nRegion: {region}";
                }

                for (int attempt = 0; attempt < 5; attempt++)
                {
                    try
                    {
                        var inserted = await InsertCustomerAccountAsync(
                            conn,
                            customerName,
                            companyName,
                            email,
                            phone,
                            accountType,
                            industry,
                            region,
                            address,
                            country,
                            postalCode,
                            state,
                            street1,
                            street2,
                            city,
                            effectiveNotes,
                            licenseUserId,
                            hasRegionColumn,
                            hasLicenseUserIdColumn,
                            hasAddressParts);

                        return Ok(new
                        {
                            success = true,
                            id = inserted.Id,
                            accountNumber = inserted.AccountNumber,
                            createdAt = inserted.CreatedAt,
                            licenseUserId,
                            message = "Customer account created successfully."
                        });
                    }
                    catch (SqlException ex) when (ex.Number is 2601 or 2627)
                    {
                        // Retry if a concurrent request generated the same AccountNumber
                        continue;
                    }
                }

                return StatusCode(500, new { success = false, error = "Unable to generate a unique account number. Please try again." });
            }
            catch (SqlException ex)
            {
                Console.WriteLine($"[CustomerAccounts] SQL Error ({ex.Number}): {ex.Message}");
                return StatusCode(500, new { success = false, error = "Failed to save customer account to the database." });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[CustomerAccounts] Unexpected Error: {ex.Message}");
                return StatusCode(500, new { success = false, error = "An unexpected error occurred while creating the customer account." });
            }
        }

        [HttpPost("wallet/topup")]
        public async Task<IActionResult> TopUpWallet([FromBody] WalletTopUpReq? req)
        {
            if (req == null)
                return BadRequest(new { success = false, error = "Request body is required." });

            var accountNumber = (req.AccountNumber ?? string.Empty).Trim();
            var paymentIntentId = (req.StripePaymentIntentId ?? string.Empty).Trim();
            var currency = string.IsNullOrWhiteSpace(req.Currency) ? "USD" : req.Currency.Trim().ToUpperInvariant();
            var description = string.IsNullOrWhiteSpace(req.Description)
                ? "Stripe wallet top-up"
                : req.Description.Trim();

            if (string.IsNullOrWhiteSpace(accountNumber))
                return BadRequest(new { success = false, error = "AccountNumber is required." });
            if (req.Amount <= 0)
                return BadRequest(new { success = false, error = "Amount must be greater than zero." });
            if (string.IsNullOrWhiteSpace(paymentIntentId))
                return BadRequest(new { success = false, error = "StripePaymentIntentId is required." });

            var connStr = LicenseController.GetDbConnectionString();
            if (string.IsNullOrWhiteSpace(connStr))
                return StatusCode(500, new { success = false, error = "Database connection is not configured." });

            try
            {
                await using var conn = new SqlConnection(connStr);
                await conn.OpenAsync();

                if (!await HasTableAsync(conn, "CustomerWallets") || !await HasTableAsync(conn, "CustomerWalletTransactions"))
                {
                    return StatusCode(500, new
                    {
                        success = false,
                        error = "Wallet tables (dbo.CustomerWallets / dbo.CustomerWalletTransactions) do not exist in the database yet."
                    });
                }

                await using var tx = (SqlTransaction)await conn.BeginTransactionAsync();
                try
                {
                    int? customerAccountId = null;
                    await using (var findCmd = new SqlCommand(
                        "SELECT TOP 1 Id FROM dbo.CustomerAccounts WHERE AccountNumber = @AccountNumber",
                        conn,
                        tx))
                    {
                        findCmd.Parameters.AddWithValue("@AccountNumber", accountNumber);
                        var res = await findCmd.ExecuteScalarAsync();
                        if (res != null && res != DBNull.Value)
                            customerAccountId = Convert.ToInt32(res);
                    }

                    if (!customerAccountId.HasValue)
                    {
                        await tx.RollbackAsync();
                        return NotFound(new { success = false, error = $"Customer account {accountNumber} not found." });
                    }

                    // Idempotency check so the same Stripe PaymentIntent never double-credits
                    await using (var dupCmd = new SqlCommand(
                        @"SELECT TOP 1 t.BalanceAfter, w.Balance
                          FROM dbo.CustomerWalletTransactions t
                          LEFT JOIN dbo.CustomerWallets w ON w.CustomerAccountId = t.CustomerAccountId
                          WHERE t.StripePaymentIntentId = @StripePaymentIntentId",
                        conn,
                        tx))
                    {
                        dupCmd.Parameters.AddWithValue("@StripePaymentIntentId", paymentIntentId);
                        await using var dupReader = await dupCmd.ExecuteReaderAsync();
                        if (await dupReader.ReadAsync())
                        {
                            var existingBalance = dupReader.IsDBNull(1) ? dupReader.GetDecimal(0) : dupReader.GetDecimal(1);
                            await dupReader.CloseAsync();
                            await tx.CommitAsync();
                            return Ok(new { success = true, balance = existingBalance, alreadyRecorded = true });
                        }
                    }

                    decimal newBalance;
                    await using (var upsertCmd = new SqlCommand(
                        @"IF EXISTS (SELECT 1 FROM dbo.CustomerWallets WITH (UPDLOCK, HOLDLOCK) WHERE CustomerAccountId = @CustomerAccountId)
                          BEGIN
                              UPDATE dbo.CustomerWallets
                              SET Balance = Balance + @Amount,
                                  UpdatedAt = SYSUTCDATETIME()
                              OUTPUT INSERTED.Balance
                              WHERE CustomerAccountId = @CustomerAccountId;
                          END
                          ELSE
                          BEGIN
                              INSERT INTO dbo.CustomerWallets (CustomerAccountId, AccountNumber, Balance, Currency, UpdatedAt)
                              OUTPUT INSERTED.Balance
                              VALUES (@CustomerAccountId, @AccountNumber, @Amount, @Currency, SYSUTCDATETIME());
                          END",
                        conn,
                        tx))
                    {
                        upsertCmd.Parameters.AddWithValue("@CustomerAccountId", customerAccountId.Value);
                        upsertCmd.Parameters.AddWithValue("@AccountNumber", accountNumber);
                        upsertCmd.Parameters.AddWithValue("@Amount", req.Amount);
                        upsertCmd.Parameters.AddWithValue("@Currency", currency);
                        newBalance = Convert.ToDecimal(await upsertCmd.ExecuteScalarAsync());
                    }

                    int txId;
                    DateTime txCreatedAt;
                    await using (var insertTxCmd = new SqlCommand(
                        @"INSERT INTO dbo.CustomerWalletTransactions
                              (CustomerAccountId, AccountNumber, TransactionType, Amount, BalanceAfter, Currency, StripePaymentIntentId, Status, Description, CreatedAt)
                          OUTPUT INSERTED.Id, INSERTED.CreatedAt
                          VALUES
                              (@CustomerAccountId, @AccountNumber, 'Deposit', @Amount, @BalanceAfter, @Currency, @StripePaymentIntentId, 'Succeeded', @Description, SYSUTCDATETIME());",
                        conn,
                        tx))
                    {
                        insertTxCmd.Parameters.AddWithValue("@CustomerAccountId", customerAccountId.Value);
                        insertTxCmd.Parameters.AddWithValue("@AccountNumber", accountNumber);
                        insertTxCmd.Parameters.AddWithValue("@Amount", req.Amount);
                        insertTxCmd.Parameters.AddWithValue("@BalanceAfter", newBalance);
                        insertTxCmd.Parameters.AddWithValue("@Currency", currency);
                        insertTxCmd.Parameters.AddWithValue("@StripePaymentIntentId", paymentIntentId);
                        insertTxCmd.Parameters.AddWithValue("@Description", description);

                        await using var txReader = await insertTxCmd.ExecuteReaderAsync();
                        await txReader.ReadAsync();
                        txId = txReader.GetInt32(0);
                        txCreatedAt = txReader.GetDateTime(1);
                    }

                    await tx.CommitAsync();

                    return Ok(new
                    {
                        success = true,
                        balance = newBalance,
                        transaction = new
                        {
                            id = txId,
                            accountNumber,
                            transactionType = "Deposit",
                            amount = req.Amount,
                            balanceAfter = newBalance,
                            currency,
                            stripePaymentIntentId = paymentIntentId,
                            status = "Succeeded",
                            description,
                            createdAt = txCreatedAt
                        }
                    });
                }
                catch
                {
                    await tx.RollbackAsync();
                    throw;
                }
            }
            catch (SqlException ex)
            {
                Console.WriteLine($"[CustomerAccounts] Wallet TopUp SQL Error ({ex.Number}): {ex.Message}");
                return StatusCode(500, new { success = false, error = "Failed to record wallet transaction in the database." });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[CustomerAccounts] Wallet TopUp Error: {ex.Message}");
                return StatusCode(500, new { success = false, error = "An unexpected error occurred while updating the wallet." });
            }
        }

        [HttpGet("{accountNumber}/wallet/transactions")]
        public async Task<IActionResult> GetWalletTransactions(string accountNumber)
        {
            var cleanAccountNumber = (accountNumber ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(cleanAccountNumber))
                return BadRequest(new { success = false, error = "AccountNumber is required." });

            var connStr = LicenseController.GetDbConnectionString();
            if (string.IsNullOrWhiteSpace(connStr))
                return StatusCode(500, new { success = false, error = "Database connection is not configured." });

            try
            {
                await using var conn = new SqlConnection(connStr);
                await conn.OpenAsync();

                if (!await HasTableAsync(conn, "CustomerWallets") || !await HasTableAsync(conn, "CustomerWalletTransactions"))
                {
                    return Ok(new
                    {
                        success = true,
                        balance = 0m,
                        currency = "USD",
                        transactions = Array.Empty<object>(),
                        tablesMissing = true
                    });
                }

                decimal balance = 0m;
                string currency = "USD";
                await using (var balCmd = new SqlCommand(
                    "SELECT TOP 1 Balance, Currency FROM dbo.CustomerWallets WHERE AccountNumber = @AccountNumber",
                    conn))
                {
                    balCmd.Parameters.AddWithValue("@AccountNumber", cleanAccountNumber);
                    await using var balReader = await balCmd.ExecuteReaderAsync();
                    if (await balReader.ReadAsync())
                    {
                        balance = balReader.GetDecimal(0);
                        currency = balReader.IsDBNull(1) ? "USD" : balReader.GetString(1);
                    }
                }

                var transactions = new List<object>();
                await using (var txCmd = new SqlCommand(
                    @"SELECT Id, AccountNumber, TransactionType, Amount, BalanceAfter, Currency, StripePaymentIntentId, Status, Description, CreatedAt
                      FROM dbo.CustomerWalletTransactions
                      WHERE AccountNumber = @AccountNumber
                      ORDER BY CreatedAt DESC, Id DESC",
                    conn))
                {
                    txCmd.Parameters.AddWithValue("@AccountNumber", cleanAccountNumber);
                    await using var txReader = await txCmd.ExecuteReaderAsync();
                    while (await txReader.ReadAsync())
                    {
                        transactions.Add(new
                        {
                            id = txReader.GetInt32(0),
                            accountNumber = txReader.GetString(1),
                            transactionType = txReader.GetString(2),
                            amount = txReader.GetDecimal(3),
                            balanceAfter = txReader.GetDecimal(4),
                            currency = txReader.GetString(5),
                            stripePaymentIntentId = txReader.IsDBNull(6) ? null : txReader.GetString(6),
                            status = txReader.GetString(7),
                            description = txReader.IsDBNull(8) ? null : txReader.GetString(8),
                            createdAt = txReader.GetDateTime(9)
                        });
                    }
                }

                return Ok(new { success = true, balance, currency, transactions });
            }
            catch (SqlException ex)
            {
                Console.WriteLine($"[CustomerAccounts] Wallet History SQL Error ({ex.Number}): {ex.Message}");
                return StatusCode(500, new { success = false, error = "Failed to load wallet transactions from the database." });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[CustomerAccounts] Wallet History Error: {ex.Message}");
                return StatusCode(500, new { success = false, error = "An unexpected error occurred while loading wallet transactions." });
            }
        }

        private static string? ValidateRequest(
            string customerName,
            string companyName,
            string email,
            string phone,
            string accountType,
            string industry,
            string address)
        {
            if (string.IsNullOrWhiteSpace(companyName))
                return "Company Name is required.";
            if (companyName.Length > 200)
                return "Company Name cannot exceed 200 characters.";
            if (customerName.Length > 200)
                return "Customer Name cannot exceed 200 characters.";

            if (string.IsNullOrWhiteSpace(email))
                return "Email is required.";
            if (email.Length > 255)
                return "Email cannot exceed 255 characters.";
            if (!IsValidEmail(email))
                return "Please enter a valid Email address.";

            if (phone.Length > 50)
                return "Phone cannot exceed 50 characters.";

            if (string.IsNullOrWhiteSpace(accountType))
                return "Account Type is required.";
            if (accountType.Length > 50)
                return "Account Type cannot exceed 50 characters.";

            if (industry.Length > 100)
                return "Industry cannot exceed 100 characters.";

            if (address.Length > 500)
                return "Address cannot exceed 500 characters.";

            return null;
        }

        private static bool IsValidEmail(string email)
        {
            try
            {
                var addr = new MailAddress(email);
                return string.Equals(addr.Address, email, StringComparison.OrdinalIgnoreCase) && email.Contains('.');
            }
            catch
            {
                return false;
            }
        }

        private static async Task<int?> FindLicenseUserIdByEmailAsync(SqlConnection conn, string email)
        {
            if (string.IsNullOrWhiteSpace(email))
                return null;

            await using var cmd = new SqlCommand(
                "SELECT TOP 1 Id FROM dbo.LicenseUsers WHERE LOWER(Email) = LOWER(@Email) ORDER BY Id DESC",
                conn);
            cmd.Parameters.AddWithValue("@Email", email.Trim());
            var result = await cmd.ExecuteScalarAsync();
            return result == null || result == DBNull.Value ? null : Convert.ToInt32(result);
        }

        private static async Task<bool> HasTableAsync(SqlConnection conn, string tableName)
        {
            await using var cmd = new SqlCommand(
                "SELECT CASE WHEN OBJECT_ID('dbo.' + @TableName, 'U') IS NOT NULL THEN 1 ELSE 0 END",
                conn);
            cmd.Parameters.AddWithValue("@TableName", tableName);
            var result = await cmd.ExecuteScalarAsync();
            return Convert.ToInt32(result) == 1;
        }

        private static async Task<bool> HasColumnAsync(SqlConnection conn, string tableName, string columnName)
        {
            await using var cmd = new SqlCommand(
                "SELECT CASE WHEN COL_LENGTH('dbo.' + @TableName, @ColumnName) IS NOT NULL THEN 1 ELSE 0 END",
                conn);
            cmd.Parameters.AddWithValue("@TableName", tableName);
            cmd.Parameters.AddWithValue("@ColumnName", columnName);
            var result = await cmd.ExecuteScalarAsync();
            return Convert.ToInt32(result) == 1;
        }

        private static async Task<(int Id, string AccountNumber, DateTime CreatedAt)> InsertCustomerAccountAsync(
            SqlConnection conn,
            string customerName,
            string companyName,
            string email,
            string phone,
            string accountType,
            string industry,
            string region,
            string address,
            string country,
            string postalCode,
            string state,
            string street1,
            string street2,
            string city,
            string notes,
            int? licenseUserId,
            bool includeRegionColumn,
            bool includeLicenseUserIdColumn,
            bool includeAddressParts)
        {
            var columns = new List<string>
            {
                "AccountNumber", "CustomerName", "CompanyName", "Email", "Phone", "AccountType", "Industry"
            };
            var values = new List<string>
            {
                "@GeneratedAccountNumber", "@CustomerName", "@CompanyName", "@Email", "@Phone", "@AccountType", "@Industry"
            };

            if (includeRegionColumn)
            {
                columns.Add("Region");
                values.Add("@Region");
            }

            columns.AddRange(new[] { "Address", "Notes", "CreatedAt" });
            values.AddRange(new[] { "@Address", "@Notes", "SYSUTCDATETIME()" });

            if (includeLicenseUserIdColumn)
            {
                columns.Add("LicenseUserId");
                values.Add("@LicenseUserId");
            }

            if (includeAddressParts)
            {
                columns.AddRange(new[] { "Country", "PostalCode", "State", "Street1", "Street2", "City" });
                values.AddRange(new[] { "@Country", "@PostalCode", "@State", "@Street1", "@Street2", "@City" });
            }

            var sql = $@"
                DECLARE @GeneratedAccountNumber NVARCHAR(8) = dbo.fn_GenerateUniqueAccountNumber();
                INSERT INTO dbo.CustomerAccounts ({string.Join(", ", columns)})
                OUTPUT INSERTED.Id, INSERTED.AccountNumber, INSERTED.CreatedAt
                VALUES ({string.Join(", ", values)});";

            await using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@CustomerName", customerName);
            cmd.Parameters.AddWithValue("@CompanyName", companyName);
            cmd.Parameters.AddWithValue("@Email", email);
            cmd.Parameters.AddWithValue("@Phone", string.IsNullOrWhiteSpace(phone) ? DBNull.Value : phone);
            cmd.Parameters.AddWithValue("@AccountType", accountType);
            cmd.Parameters.AddWithValue("@Industry", string.IsNullOrWhiteSpace(industry) ? DBNull.Value : industry);
            if (includeRegionColumn)
            {
                cmd.Parameters.AddWithValue("@Region", string.IsNullOrWhiteSpace(region) ? DBNull.Value : region);
            }
            cmd.Parameters.AddWithValue("@Address", string.IsNullOrWhiteSpace(address) ? DBNull.Value : address);
            cmd.Parameters.AddWithValue("@Notes", string.IsNullOrWhiteSpace(notes) ? DBNull.Value : notes);
            if (includeLicenseUserIdColumn)
            {
                cmd.Parameters.AddWithValue("@LicenseUserId", licenseUserId.HasValue ? licenseUserId.Value : DBNull.Value);
            }
            if (includeAddressParts)
            {
                cmd.Parameters.AddWithValue("@Country", string.IsNullOrWhiteSpace(country) ? DBNull.Value : country);
                cmd.Parameters.AddWithValue("@PostalCode", string.IsNullOrWhiteSpace(postalCode) ? DBNull.Value : postalCode);
                cmd.Parameters.AddWithValue("@State", string.IsNullOrWhiteSpace(state) ? DBNull.Value : state);
                cmd.Parameters.AddWithValue("@Street1", string.IsNullOrWhiteSpace(street1) ? DBNull.Value : street1);
                cmd.Parameters.AddWithValue("@Street2", string.IsNullOrWhiteSpace(street2) ? DBNull.Value : street2);
                cmd.Parameters.AddWithValue("@City", string.IsNullOrWhiteSpace(city) ? DBNull.Value : city);
            }

            await using var reader = await cmd.ExecuteReaderAsync();
            if (!await reader.ReadAsync())
                throw new InvalidOperationException("Insert did not return the created customer account.");

            return (
                reader.GetInt32(0),
                reader.GetString(1),
                reader.GetDateTime(2)
            );
        }
    }

    public sealed class CreateCustomerAccountReq
    {
        public string? CustomerName { get; set; }
        public string? CompanyName { get; set; }
        public string? Email { get; set; }
        public string? Phone { get; set; }
        public string? AccountType { get; set; }
        public string? Industry { get; set; }
        public string? Region { get; set; }
        public string? Country { get; set; }
        public string? PostalCode { get; set; }
        public string? State { get; set; }
        public string? Street1 { get; set; }
        public string? Street2 { get; set; }
        public string? City { get; set; }
        public string? Address { get; set; }
        public string? Notes { get; set; }
        public string? OwnerEmail { get; set; }
    }

    public sealed class WalletTopUpReq
    {
        public string? AccountNumber { get; set; }
        public decimal Amount { get; set; }
        public string? Currency { get; set; }
        public string? StripePaymentIntentId { get; set; }
        public string? Description { get; set; }
    }
}