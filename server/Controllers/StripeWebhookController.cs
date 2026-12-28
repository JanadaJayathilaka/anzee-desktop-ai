using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Stripe;

namespace AnzeeBackendAPI.Controllers
{
    [ApiController]
    [Route("api/stripe")]
    public class StripeWebhookController : ControllerBase
    {
        [HttpPost("webhook")]
        public async Task<IActionResult> HandleWebhook()
        {
            var json = await new StreamReader(HttpContext.Request.Body).ReadToEndAsync();
            var stripeSignature = Request.Headers["Stripe-Signature"];
            var webhookSecret = (Environment.GetEnvironmentVariable("ANZEE_WEBHOOK_SEC") ?? string.Empty).Trim().Trim('"');

            if (string.IsNullOrWhiteSpace(webhookSecret) || webhookSecret == "whsec_...")
            {
                return BadRequest(new { error = "Stripe webhook secret (ANZEE_WEBHOOK_SEC) is not configured on the server." });
            }

            Event stripeEvent;
            try
            {
                stripeEvent = EventUtility.ConstructEvent(json, stripeSignature, webhookSecret);
            }
            catch (Exception ex)
            {
                return BadRequest(new { error = "Invalid Stripe Signature", message = ex.Message });
            }

            if (stripeEvent.Type == Events.CheckoutSessionCompleted)
            {
                var session = stripeEvent.Data.Object as Stripe.Checkout.Session;
                var customerEmail = session?.CustomerDetails?.Email;
                if (string.IsNullOrWhiteSpace(customerEmail) && session?.Metadata != null && session.Metadata.TryGetValue("email", out var metaEmail))
                {
                    customerEmail = metaEmail;
                }

                var customerName = session?.CustomerDetails?.Name;
                if (string.IsNullOrWhiteSpace(customerName) && session?.Metadata != null && session.Metadata.TryGetValue("name", out var metaName))
                {
                    customerName = metaName;
                }

                if (!string.IsNullOrWhiteSpace(customerEmail))
                {
                    await RegisterPurchaseInDbAsync(customerEmail.Trim(), customerName, session?.Id);
                }
            }
            else if (stripeEvent.Type == Events.PaymentIntentSucceeded)
            {
                var paymentIntent = stripeEvent.Data.Object as PaymentIntent;
                var customerEmail = paymentIntent?.ReceiptEmail;
                if (string.IsNullOrWhiteSpace(customerEmail) && paymentIntent?.Metadata != null && paymentIntent.Metadata.TryGetValue("email", out var metaEmail))
                {
                    customerEmail = metaEmail;
                }

                string? customerName = null;
                if (paymentIntent?.Metadata != null && paymentIntent.Metadata.TryGetValue("name", out var metaName))
                {
                    customerName = metaName;
                }

                if (!string.IsNullOrWhiteSpace(customerEmail))
                {
                    await RegisterPurchaseInDbAsync(customerEmail.Trim(), customerName, paymentIntent?.Id);
                }
            }

            return Ok(new { received = true });
        }

        private static async Task RegisterPurchaseInDbAsync(string email, string? name, string? sessionId = null)
        {
            var connStr = LicenseController.GetDbConnectionString();
            await using var conn = new SqlConnection(connStr);
            await conn.OpenAsync();

            var cmd = new SqlCommand(@"
                IF NOT EXISTS (SELECT 1 FROM Purchases WHERE (Email = @Email AND @SessionId IS NULL) OR (StripeSessionId = @SessionId AND @SessionId IS NOT NULL))
                BEGIN
                    INSERT INTO Purchases (Email, PaidAt, Status, LicenseIssued, StripeSessionId)
                    VALUES (@Email, GETUTCDATE(), 'paid', 0, @SessionId)
                END;

                UPDATE LicenseUsers SET PaymentStatus = 'Paid' WHERE Email = @Email;", conn);

            cmd.Parameters.AddWithValue("@Email", email);
            cmd.Parameters.AddWithValue("@SessionId", (object?)sessionId ?? DBNull.Value);
            await cmd.ExecuteNonQueryAsync();

            // Ensure customer has an unlock key generated and sent
            var checkCmd = new SqlCommand("SELECT UnlockKey, Name FROM LicenseUsers WHERE Email = @Email", conn);
            checkCmd.Parameters.AddWithValue("@Email", email);
            await using var reader = await checkCmd.ExecuteReaderAsync();

            string? existingKey = null;
            string userName = name ?? "Valued Customer";
            if (await reader.ReadAsync())
            {
                if (!reader.IsDBNull(0)) existingKey = reader.GetString(0);
                if (!reader.IsDBNull(1)) userName = reader.GetString(1);
            }
            reader.Close();

            if (string.IsNullOrWhiteSpace(existingKey))
            {
                var unlockKey = LicenseController.GenerateUnlockKey();
                var unlockKeyHash = LicenseController.HashUnlockKey(unlockKey);

                var updateCmd = new SqlCommand(@"
                    IF EXISTS (SELECT 1 FROM LicenseUsers WHERE Email = @Email)
                    BEGIN
                        UPDATE LicenseUsers SET UnlockKey = @Hash, UnlockKeyCreatedAt = GETUTCDATE() WHERE Email = @Email
                    END
                    ELSE
                    BEGIN
                        INSERT INTO LicenseUsers (CusId, Name, Email, EncryptedProcId, ContactNum, UnlockKey, PaymentStatus, IsLicensed, CreatedAt, UnlockKeyCreatedAt, street1, street2, city, Country, PostalCode)
                        VALUES (@Email, @Name, @Email, '', '', @Hash, 'Paid', 0, GETUTCDATE(), GETUTCDATE(), '', '', '', '', '')
                    END", conn);
                updateCmd.Parameters.AddWithValue("@Hash", unlockKeyHash);
                updateCmd.Parameters.AddWithValue("@Email", email);
                updateCmd.Parameters.AddWithValue("@Name", userName);
                await updateCmd.ExecuteNonQueryAsync();
            }
        }
    }
}
