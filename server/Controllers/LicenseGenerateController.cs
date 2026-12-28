using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using System.Security.Cryptography;
using System.Text;

namespace AnzeeBackendAPI.Controllers
{
    [ApiController]
    [Route("api/license")]
    public class LicenseGenerateController : ControllerBase
    {
        [HttpPost("generate")]
        public async Task<IActionResult> GenerateLicense([FromBody] LicenseReq req)
        {
            if (string.IsNullOrWhiteSpace(req.Email) || string.IsNullOrWhiteSpace(req.MachineId))
                return BadRequest(new { error = "Email and MachineId are required." });

            var connStr = $"Server={Env("ANZEE_DB_SERVER")};Database={Env("ANZEE_DB_NAME")};User Id={Env("ANZEE_DB_USER")};Password={Env("ANZEE_DB_PASSWORD")};TrustServerCertificate=True;";
            await using var conn = new SqlConnection(connStr);
            await conn.OpenAsync();

            // 1. PAYMENT GATE CHECK: Ensure user has a confirmed paid purchase in DB
            var checkCmd = new SqlCommand(
                "SELECT 1 FROM Purchases WHERE Email = @Email AND Status = 'paid' AND LicenseIssued = 0", conn);
            checkCmd.Parameters.AddWithValue("@Email", req.Email);

            var hasPaid = await checkCmd.ExecuteScalarAsync();
            if (hasPaid == null)
            {
                return StatusCode(403, new { error = "No unissued paid purchase found for this email. Please complete purchase first." });
            }

            // 2. RSA SIGNATURE GENERATION using Server's RSA Private Key
            string privateKeyPem = Env("ANZEE_RSA_PRIVATE_KEY");
            using var rsa = RSA.Create();
            rsa.ImportFromPem(privateKeyPem);

            var licenseData = $"{req.Email}|{req.MachineId}";
            var dataBytes = Encoding.UTF8.GetBytes(licenseData);
            var signatureBytes = rsa.SignData(dataBytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var base64Sig = Convert.ToBase64String(signatureBytes);

            var fullLicensePayload = $"{licenseData}|{base64Sig}";

            // 3. MARK PURCHASE AS ISSUED IN DATABASE
            var updateCmd = new SqlCommand(
                "UPDATE Purchases SET LicenseIssued = 1, MachineId = @MachineId WHERE Email = @Email", conn);
            updateCmd.Parameters.AddWithValue("@MachineId", req.MachineId);
            updateCmd.Parameters.AddWithValue("@Email", req.Email);
            await updateCmd.ExecuteNonQueryAsync();

            return Ok(new { licenseKey = fullLicensePayload });
        }

        private static string Env(string key) => Environment.GetEnvironmentVariable(key) ?? string.Empty;
    }

    public record LicenseReq(string Email, string MachineId);
}
