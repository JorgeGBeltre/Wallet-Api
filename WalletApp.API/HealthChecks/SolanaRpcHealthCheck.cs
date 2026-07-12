using Microsoft.Extensions.Diagnostics.HealthChecks;
using WalletApp.Application.Interfaces;

namespace WalletApp.API.HealthChecks;

/// <summary>Readiness check that probes the configured Solana RPC node.</summary>
public sealed class SolanaRpcHealthCheck : IHealthCheck
{
    private readonly ISolanaBlockchainService _solana;

    public SolanaRpcHealthCheck(ISolanaBlockchainService solana) => _solana = solana;

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            var healthy = await _solana.IsHealthyAsync();
            return healthy
                ? HealthCheckResult.Healthy("Solana RPC reachable.")
                : HealthCheckResult.Unhealthy("Solana RPC reported unhealthy.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Solana RPC probe failed.", ex);
        }
    }
}
