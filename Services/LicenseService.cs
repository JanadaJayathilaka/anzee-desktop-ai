// ============================================================
// Services/LicenseService.cs
// Startup license gate: reads license.lic, decrypts, and
// validates the Processor ID against the current machine.
// ============================================================

/// <summary>
/// Orchestrates the machine-lock license check performed at application startup.
/// </summary>
public sealed class LicenseService
{
    private const string LicenseFileName = "license.lic";
    private readonly ILogger<LicenseService> _logger;

    private static string LicensePath =>
        Path.Combine(AppContext.BaseDirectory, LicenseFileName);

    /// <summary>Initialises the service with its logger.</summary>
    public LicenseService(ILogger<LicenseService> logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// Checks whether a valid license exists for the current machine.
    /// <list type="bullet">
    ///   <item><description>If <c>license.lic</c> is absent → invalid.</description></item>
    ///   <item><description>If the file cannot be decrypted → invalid.</description></item>
    ///   <item><description>If the decrypted value does not match the current Processor ID → invalid.</description></item>
    ///   <item><description>Otherwise → valid.</description></item>
    /// </list>
    /// </summary>
    /// <returns>A <see cref="LicenseCheckResult"/> describing validity and the reason.</returns>
    public LicenseCheckResult CheckLicense()
    {
        if (!File.Exists(LicensePath))
        {
            _logger.LogInformation("license.lic not found — redirecting to registration.");
            return new LicenseCheckResult(false, "License file not found.");
        }

        try
        {
            var content = File.ReadAllText(LicensePath).Trim();
            var currentProcId = CryptoService.GetProcessorId();

            // 1. Check RSA Asymmetric Signed Payload Format: "email|procId|signature"
            if (content.Contains('|'))
            {
                var parts = content.Split('|');
                if (parts.Length == 3)
                {
                    string email = parts[0];
                    string procId = parts[1];
                    string signature = parts[2];

                    string dataToVerify = $"{email}|{procId}";
                    bool isSignatureValid = CryptoService.VerifyRsaSignature(dataToVerify, signature, CryptoService.EmbeddedRsaPublicKey);

                    if (!isSignatureValid)
                    {
                        _logger.LogWarning("License RSA signature is invalid or forged.");
                        return new LicenseCheckResult(false, "Invalid or forged license signature.");
                    }

                    if (!string.Equals(procId, currentProcId, StringComparison.OrdinalIgnoreCase))
                    {
                        _logger.LogWarning("License processor ID ({ProcId}) does not match current machine ({CurrentProcId}).", procId, currentProcId);
                        return new LicenseCheckResult(false, "License is not valid for this machine.");
                    }

                    _logger.LogInformation("RSA License validated successfully for {Email} on this machine.", email);
                    return new LicenseCheckResult(true, "License is valid.");
                }
            }

            // 2. Legacy AES Decryption Check (Fallback)
            var decryptedProcId = CryptoService.Decrypt(content);

            if (string.Equals(decryptedProcId, currentProcId, StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogInformation("Legacy AES License validated successfully for this machine.");
                return new LicenseCheckResult(true, "License is valid.");
            }

            _logger.LogWarning("License file does not match this machine — redirecting to registration.");
            return new LicenseCheckResult(false, "License is not valid for this machine.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to read or decrypt license.lic — treating as unlicensed.");
            return new LicenseCheckResult(false, "License file is corrupt or unreadable.");
        }
    }


    /// <summary>
    /// Writes the AES-encrypted Processor ID (Base64) to <c>license.lic</c>
    /// in <see cref="AppContext.BaseDirectory"/>.
    /// The file contains only the single Base64 line — no JSON wrapper, no plain text.
    /// </summary>
    /// <param name="encryptedProcId">The Base64 AES ciphertext of the Processor ID.</param>
    public void WriteLicense(string encryptedProcId)
    {
        try
        {
            File.WriteAllText(LicensePath, encryptedProcId);
            _logger.LogInformation("license.lic written successfully.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to write license.lic.");
            throw;
        }
    }




}
