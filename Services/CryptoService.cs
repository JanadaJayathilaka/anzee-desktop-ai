// ============================================================
// Services/CryptoService.cs
// AES-256 encryption/decryption, WMI Processor ID retrieval,
// unlock key generation, and SHA-256 hashing.
//
// SECURITY: MasterSecretKey ONLY exists in compiled code.
//           It must never appear in any config file.
// ============================================================

using System.Management;
using System.Security.Cryptography;
using System.Text;

/// <summary>
/// Provides cryptographic operations for the licensing system.
/// All sensitive data (Processor ID, unlock keys) are handled
/// in memory only and are never written to logs or config files.
/// </summary>
public static class CryptoService
{
    // -------------------------------------------------------
    // CRITICAL: This key MUST only exist inside compiled code.
    // Never move it to appsettings.json or any runtime file.
    // -------------------------------------------------------
    private const string MasterSecretKey = "AnzeePrivAI#Law$Hub@2024!Xcrypt9Key32B";

    /// <summary>Derives the 32-byte AES key from the master secret using SHA-256.</summary>
    private static byte[] GetKeyBytes()
    {
        using var sha = SHA256.Create();
        return sha.ComputeHash(Encoding.UTF8.GetBytes(MasterSecretKey));
    }

    /// <summary>
    /// AES-256-CBC encrypts <paramref name="plainText"/> and returns a
    /// Base64 string with the IV prepended (first 16 bytes).
    /// </summary>
    public static string Encrypt(string plainText)
    {
        using var aes = Aes.Create();
        aes.Key = GetKeyBytes();
        aes.GenerateIV();

        using var enc = aes.CreateEncryptor();
        var plain = Encoding.UTF8.GetBytes(plainText);
        var cipher = enc.TransformFinalBlock(plain, 0, plain.Length);

        // Layout: [16 bytes IV][ciphertext]
        var result = new byte[aes.IV.Length + cipher.Length];
        Buffer.BlockCopy(aes.IV, 0, result, 0, aes.IV.Length);
        Buffer.BlockCopy(cipher, 0, result, aes.IV.Length, cipher.Length);

        return Convert.ToBase64String(result);
    }

    /// <summary>
    /// Decrypts a Base64 ciphertext produced by <see cref="Encrypt"/>.
    /// The first 16 bytes of the decoded data are treated as the IV.
    /// </summary>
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

    private static string? _cachedProcessorId;

    /// <summary>
    /// Returns the current machine's Processor ID via WMI.
    /// Falls back to "UNKNOWN" if WMI is blocked or unavailable.
    /// The plain ID is never logged.
    /// </summary>
    public static string GetProcessorId()
    {
        if (_cachedProcessorId != null)
        {
            return _cachedProcessorId;
        }

        try
        {
#pragma warning disable CA1416 // WMI is Windows-only; this app is Windows-only (OutputType=WinExe)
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
            // WMI blocked — fall through to UNKNOWN
        }

        _cachedProcessorId = "UNKNOWN";
        return _cachedProcessorId;
    }

    /// <summary>
    /// Generates a random unlock key in the format XXXXXX-XXXXXX-XXXXXX-XXXXXX
    /// using a cryptographically secure RNG.
    /// </summary>
    public static string GenerateUnlockKey()
    {
        const string chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
        var rng = RandomNumberGenerator.GetBytes(24);
        var sb = new StringBuilder(29);

        for (int i = 0; i < 24; i++)
        {
            if (i > 0 && i % 6 == 0) sb.Append('-');
            sb.Append(chars[rng[i] % chars.Length]);
        }

        return sb.ToString();
    }

    /// <summary>
    /// Computes the SHA-256 hash of an unlock key (dashes stripped, upper-cased)
    /// and returns the result as a lowercase hex string.
    /// Keys are always stored hashed; plain keys are never persisted.
    /// </summary>
    public static string HashUnlockKey(string unlockKey)
    {
        var normalized = unlockKey.Replace("-", "").ToUpperInvariant();
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}
