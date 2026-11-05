namespace WalletApp.Infrastructure.External.Notifications;

public sealed class SmsOptions
{
    public const string SectionName = "Sms";

    public string Provider { get; set; } = "log";
    public string AccountSid { get; set; } = string.Empty;
    public string AuthToken { get; set; } = string.Empty;
    public string FromNumber { get; set; } = string.Empty;

    public bool IsTwilioConfigured =>
        string.Equals(Provider, "twilio", System.StringComparison.OrdinalIgnoreCase) &&
        !string.IsNullOrWhiteSpace(AccountSid) &&
        !AccountSid.StartsWith("CHANGE_ME", System.StringComparison.OrdinalIgnoreCase) &&
        !string.IsNullOrWhiteSpace(AuthToken) &&
        !AuthToken.StartsWith("CHANGE_ME", System.StringComparison.OrdinalIgnoreCase) &&
        !string.IsNullOrWhiteSpace(FromNumber);
}

