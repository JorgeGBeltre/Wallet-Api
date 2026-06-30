namespace WalletApp.Infrastructure.External.Notifications;

/// <summary>SMTP settings for outgoing transactional email (OTP, verification, alerts).</summary>
public sealed class EmailOptions
{
    public const string SectionName = "Email";

    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 587;
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string FromAddress { get; set; } = "no-reply@walletapp.com";
    public string FromName { get; set; } = "WalletApp";

    /// <summary>Use STARTTLS (typical for port 587). When false, port 465 uses implicit SSL.</summary>
    public bool UseStartTls { get; set; } = true;
}
