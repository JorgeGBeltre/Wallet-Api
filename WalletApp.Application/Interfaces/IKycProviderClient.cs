using WalletApp.Application.DTOs;
using WalletApp.Shared;

namespace WalletApp.Application.Interfaces;

/// <summary>
/// Talks to the real KYC provider (e.g. Sumsub) to mint a short-lived SDK/access token for a
/// user's verification flow. The concrete implementation lives in the Infrastructure layer so
/// the Application layer stays free of HTTP/HMAC concerns.
/// </summary>
public interface IKycProviderClient
{
    /// <summary>True once the provider's credentials (provider name + API token + secret) are configured.</summary>
    bool IsConfigured { get; }

    /// <summary>
    /// Requests an SDK token for <paramref name="userId"/> from the configured provider.
    /// Must only be called when <see cref="IsConfigured"/> is true.
    /// </summary>
    Task<Result<KycTokenResponse>> GetSdkTokenAsync(Guid userId);
}
