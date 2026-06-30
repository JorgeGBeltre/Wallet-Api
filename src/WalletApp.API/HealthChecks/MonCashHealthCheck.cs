using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace WalletApp.API.HealthChecks;

/// <summary>
/// Configuration readiness check for MonCash. Reports Degraded when credentials are absent or
/// still the sandbox placeholders, so the integration's real-world readiness is visible without
/// calling MonCash on every probe.
/// </summary>
public sealed class MonCashHealthCheck : IHealthCheck
{
    private readonly IConfiguration _config;

    public MonCashHealthCheck(IConfiguration config) => _config = config;

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var clientId = _config["MonCash:ClientId"];
        var clientSecret = _config["MonCash:ClientSecret"];

        var configured =
            !string.IsNullOrWhiteSpace(clientId) && !clientId!.Contains("placeholder") &&
            !string.IsNullOrWhiteSpace(clientSecret) && !clientSecret!.Contains("placeholder");

        return Task.FromResult(configured
            ? HealthCheckResult.Healthy("MonCash is configured.")
            : HealthCheckResult.Degraded("MonCash credentials are not configured (using sandbox placeholders)."));
    }
}
