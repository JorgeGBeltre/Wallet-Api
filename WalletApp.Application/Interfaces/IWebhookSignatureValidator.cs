namespace WalletApp.Application.Interfaces;

/// <summary>
/// Validates HMAC-SHA256 signatures on inbound provider webhooks (MonCash, PayPal, KYC).
/// The shared secret per provider is resolved from configuration / Key Vault.
/// </summary>
public interface IWebhookSignatureValidator
{
    /// <summary>
    /// Returns true when <paramref name="signatureHeader"/> matches the HMAC-SHA256 of
    /// <paramref name="rawBody"/> computed with the secret configured for <paramref name="provider"/>.
    /// </summary>
    bool IsValid(string provider, string rawBody, string? signatureHeader);
}
