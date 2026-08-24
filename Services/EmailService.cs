// ============================================================
// Services/EmailService.cs
// SMTP email sending via MailKit + MimeKit.
// Reads configuration from the "Smtp" section of appsettings.json.
// ============================================================

using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

/// <summary>
/// Sends transactional emails for the licensing system using MailKit.
/// Configuration is read from the <c>Smtp</c> section of appsettings.json.
/// </summary>
public sealed class EmailService
{
    private readonly string _host;
    private readonly int _port;
    private readonly string _username;
    private readonly string _password;
    private readonly string _fromName;
    private readonly string _fromAddress;
    private readonly ILogger<EmailService> _logger;

    /// <summary>
    /// Initialises the service from the <c>Smtp</c> configuration section.
    /// </summary>
    public EmailService(IConfiguration configuration, ILogger<EmailService> logger)
    {
        var smtp = configuration.GetSection("Smtp");
        _host        = smtp["Host"]        ?? "smtp.gmail.com";
        _port        = smtp.GetValue<int>("Port", 587);
        _username    = smtp["Username"]    ?? string.Empty;
        _password    = smtp["Password"]    ?? string.Empty;
        _fromName    = smtp["FromName"]    ?? "Anzee Private AI";
        _fromAddress = smtp["FromAddress"] ?? _username;
        _logger      = logger;
    }

    /// <summary>
    /// Sends a professional HTML email containing the unlock key to the registered user.
    /// The key is displayed prominently and instructions guide the user to the activation screen.
    /// </summary>
    /// <param name="toEmail">Recipient email address.</param>
    /// <param name="toName">Recipient full name.</param>
    /// <param name="unlockKey">Plain-text unlock key (format: XXXXXX-XXXXXX-XXXXXX-XXXXXX).</param>
    public async Task SendUnlockKeyEmailAsync(string toEmail, string toName, string unlockKey)
    {
        try
        {
            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(_fromName, _fromAddress));
            message.To.Add(new MailboxAddress(toName, toEmail));
            message.Subject = "Your Anzee Private AI Activation Key";

            var bodyBuilder = new BodyBuilder
            {
                HtmlBody = BuildHtmlBody(toName, unlockKey)
            };
            message.Body = bodyBuilder.ToMessageBody();

            using var client = new SmtpClient();
            await client.ConnectAsync(_host, _port, SecureSocketOptions.StartTls);
            await client.AuthenticateAsync(_username, _password);
            await client.SendAsync(message);
            await client.DisconnectAsync(quit: true);

            _logger.LogInformation("Unlock key email sent to {Email}.", toEmail);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send unlock key email to {Email}.", toEmail);
            throw;
        }
    }

    // ------------------------------------------------------------------
    // Private helpers
    // ------------------------------------------------------------------

    private static string BuildHtmlBody(string name, string unlockKey)
    {
        return $@"<!DOCTYPE html>
<html lang=""en"">
<head>
  <meta charset=""UTF-8"">
  <meta name=""viewport"" content=""width=device-width, initial-scale=1.0"">
  <title>Anzee Private AI — Activation Key</title>
  <style>
    * {{ box-sizing: border-box; margin: 0; padding: 0; }}
    body {{ background: #0f172a; font-family: 'Segoe UI', Arial, sans-serif; color: #e2e8f0; padding: 32px 16px; }}
    .card {{
      max-width: 560px; margin: 0 auto;
      background: #1e293b; border-radius: 16px;
      border: 1px solid #334155; overflow: hidden;
    }}
    .header {{
      background: linear-gradient(135deg, #1e3a8a 0%, #1d4ed8 100%);
      padding: 32px; text-align: center;
    }}
    .header h1 {{ font-size: 22px; font-weight: 700; color: #fff; letter-spacing: 0.5px; }}
    .header p  {{ font-size: 13px; color: #bfdbfe; margin-top: 4px; }}
    .body {{ padding: 32px; }}
    .greeting {{ font-size: 16px; color: #cbd5e1; margin-bottom: 20px; }}
    .key-box {{
      background: #0f172a; border: 2px solid #3b82f6;
      border-radius: 12px; padding: 24px; text-align: center;
      margin: 24px 0;
    }}
    .key-label {{ font-size: 12px; text-transform: uppercase; letter-spacing: 1px; color: #64748b; margin-bottom: 10px; }}
    .key-value {{ font-size: 26px; font-weight: 700; color: #60a5fa; letter-spacing: 4px; font-family: 'Courier New', monospace; }}
    .instructions {{ background: #0f172a; border-radius: 10px; padding: 20px; margin-top: 20px; }}
    .instructions h3 {{ font-size: 14px; font-weight: 600; color: #94a3b8; margin-bottom: 12px; text-transform: uppercase; letter-spacing: 0.5px; }}
    .instructions ol {{ padding-left: 18px; color: #94a3b8; font-size: 14px; line-height: 1.8; }}
    .instructions li {{ margin-bottom: 4px; }}
    .notice {{ font-size: 12px; color: #475569; text-align: center; margin-top: 24px; border-top: 1px solid #1e293b; padding-top: 20px; }}
    .footer {{ background: #0f172a; padding: 16px 32px; text-align: center; font-size: 11px; color: #475569; }}
  </style>
</head>
<body>
  <div class=""card"">
    <div class=""header"">
      <h1>⚖ Chancellor &amp; Gallaha Law Company</h1>
      <p>Anzee Private AI — License Activation</p>
    </div>
    <div class=""body"">
      <p class=""greeting"">Hello {System.Web.HttpUtility.HtmlEncode(name)},</p>
      <p style=""color:#94a3b8;font-size:14px;line-height:1.7;"">
        Thank you for your purchase. Your Anzee Private AI activation key is ready.
        Please keep this key confidential — it is tied to the machine where you registered.
      </p>

      <div class=""key-box"">
        <div class=""key-label"">Your Activation Key</div>
        <div class=""key-value"">{System.Web.HttpUtility.HtmlEncode(unlockKey)}</div>
      </div>

      <div class=""instructions"">
        <h3>How to activate</h3>
        <ol>
          <li>Open Anzee Private AI on the registered machine.</li>
          <li>You will be taken to the <strong>Activation</strong> screen automatically.</li>
          <li>Enter the key above exactly as shown (dashes included).</li>
          <li>Click <strong>Activate</strong> — the application will launch immediately.</li>
        </ol>
      </div>

      <p class=""notice"">
        This key is locked to your machine. If you need to transfer your license,
        please contact your system administrator.<br><br>
        &copy; {DateTime.UtcNow.Year} Chancellor &amp; Gallaha Law Company — Anzee Private AI V01.004
      </p>
    </div>
    <div class=""footer"">
      This is an automated message from Anzee Private AI. Please do not reply to this email.
    </div>
  </div>
</body>
</html>";
    }
}
