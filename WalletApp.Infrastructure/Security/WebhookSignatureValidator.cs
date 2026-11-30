using System;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using WalletApp.Application.Interfaces;

namespace WalletApp.Infrastructure.Security;

/// <summary>
/// HMAC-SHA256 webhook signature validator. Secrets are read from
/// configuration under "Webhooks:{Provider}:Secret" (move to Key Vault in production).
/// </summary>
public sealed class WebhookSignatureValidator : IWebhookSignatureValidator
{
    private readonly IConfiguration _configuration;
    private readonly ILogger<WebhookSignatureValidator> _logger;

    public WebhookSignatureValidator(IConfiguration configuration, ILogger<WebhookSignatureValidator> logger)
    {
        _configuration = configuration;
        _logger = logger;
    }

    public bool IsValid(string provider, string rawBody, string? signatureHeader)
    {
        if (string.IsNullOrWhiteSpace(signatureHeader))
        {
            _logger.LogWarning("Webhook from {Provider} rejected: missing signature header", provider);
            return false;
        }

        var secret = _configuration[$"Webhooks:{provider}:Secret"];
        if (string.IsNullOrWhiteSpace(secret) ||
            secret.Trim().Length < 16 ||
            secret.StartsWith("CHANGE_ME", StringComparison.OrdinalIgnoreCase) ||
            secret.Contains("your_", StringComparison.OrdinalIgnoreCase) ||
            secret.Contains("placeholder", StringComparison.OrdinalIgnoreCase) ||
            secret.Contains("default", StringComparison.OrdinalIgnoreCase))
        {
            // Fail closed: a missing or placeholder secret must never be treated as a valid signature.
            _logger.LogError("Webhook secret for provider {Provider} is unconfigured or uses a placeholder value", provider);
            return false;
        }

        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var computed = hmac.ComputeHash(Encoding.UTF8.GetBytes(rawBody ?? string.Empty));
        var computedHex = Convert.ToHexString(computed).ToLowerInvariant();

        // Accept either a raw hex digest or a "sha256=" prefixed digest (GitHub/Stripe style).
        var provided = signatureHeader.Trim();
        var eq = provided.IndexOf('=');
        if (eq >= 0 && provided[..eq].StartsWith("sha256", StringComparison.OrdinalIgnoreCase))
            provided = provided[(eq + 1)..];
        provided = provided.ToLowerInvariant();

        var providedBytes = Encoding.UTF8.GetBytes(provided);
        var computedBytes = Encoding.UTF8.GetBytes(computedHex);

        var match = CryptographicOperations.FixedTimeEquals(providedBytes, computedBytes);
        if (!match)
            _logger.LogWarning("Webhook from {Provider} rejected: signature mismatch", provider);

        return match;
    }
}
