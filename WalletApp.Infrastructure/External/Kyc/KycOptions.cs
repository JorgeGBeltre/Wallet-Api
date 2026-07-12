namespace WalletApp.Infrastructure.External.Kyc;

/// <summary>
/// KYC identity-verification provider settings (Sumsub today). All fields default to empty,
/// which keeps the provider "not configured" so <see cref="SumsubKycProviderClient"/> stays
/// in its honest not-available fallback until real credentials are supplied.
/// </summary>
public sealed class KycOptions
{
    public const string SectionName = "Kyc";

    /// <summary>Provider identifier, e.g. "sumsub". Case-insensitive.</summary>
    public string Provider { get; set; } = string.Empty;

    /// <summary>Sumsub X-App-Token (app token).</summary>
    public string ApiToken { get; set; } = string.Empty;

    /// <summary>Sumsub secret key used to HMAC-sign requests.</summary>
    public string SecretKey { get; set; } = string.Empty;

    public string BaseUrl { get; set; } = "https://api.sumsub.com";

    /// <summary>Verification level configured in the Sumsub dashboard.</summary>
    public string LevelName { get; set; } = "basic-kyc-level";
}
