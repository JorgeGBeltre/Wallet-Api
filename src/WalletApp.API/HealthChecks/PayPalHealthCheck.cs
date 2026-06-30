using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace WalletApp.API.HealthChecks;

/// <summary>
/// Configuration readiness check for PayPal. Deliberately does NOT call PayPal on every probe
/// (that would burn rate limits and add latency); it reports whether the credentials and webhook
/// id needed for the integration to function are present.
/// </summary>
public sealed class PayPalHealthCheck : IHealthCheck
{
    private readonly IConfiguration _config;

    public PayPalHealthCheck(IConfiguration config) => _config = config;

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var hasCredentials = !string.IsNullOrWhiteSpace(_config["PayPal:ClientId"])
                          && !string.IsNullOrWhiteSpace(_config["PayPal:ClientSecret"]);
        var hasWebhookId = !string.IsNullOrWhiteSpace(_config["PayPal:WebhookId"]);

        if (!hasCredentials)
            return Task.FromResult(HealthCheckResult.Degraded("PayPal credentials are not configured."));

        if (!hasWebhookId)
            return Task.FromResult(HealthCheckResult.Degraded("PayPal credentials set but WebhookId is missing (webhooks cannot be verified)."));

        return Task.FromResult(HealthCheckResult.Healthy("PayPal is configured."));
    }
}
