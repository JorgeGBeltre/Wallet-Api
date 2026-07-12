using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace WalletApp.API.HealthChecks;

/// <summary>
/// Configuration readiness check for Stripe. Deliberately does NOT call Stripe on every probe;
/// it reports whether the secret key and webhook signing secret required for the integration to
/// function (payment-intent creation + verified webhooks) are present.
/// </summary>
public sealed class StripeHealthCheck : IHealthCheck
{
    private readonly IConfiguration _config;

    public StripeHealthCheck(IConfiguration config) => _config = config;

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var hasSecretKey = !string.IsNullOrWhiteSpace(_config["Stripe:SecretKey"]);
        var hasWebhookSecret = !string.IsNullOrWhiteSpace(_config["Stripe:WebhookSecret"]);

        if (!hasSecretKey)
            return Task.FromResult(HealthCheckResult.Degraded("Stripe secret key is not configured."));

        if (!hasWebhookSecret)
            return Task.FromResult(HealthCheckResult.Degraded("Stripe secret key set but webhook signing secret is missing (webhooks cannot be verified)."));

        return Task.FromResult(HealthCheckResult.Healthy("Stripe is configured."));
    }
}
