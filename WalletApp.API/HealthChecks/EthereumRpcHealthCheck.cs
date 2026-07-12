using Microsoft.Extensions.Diagnostics.HealthChecks;
using WalletApp.Application.Interfaces;

namespace WalletApp.API.HealthChecks;

/// <summary>
/// Informational check that probes the configured Ethereum RPC. Reports Degraded (never Unhealthy)
/// when the RPC is unconfigured or unreachable, so ETH being optional/keyless-degraded on a dev box
/// never drags overall readiness down. Not tagged "ready" — it does not gate /health/ready.
/// </summary>
public sealed class EthereumRpcHealthCheck : IHealthCheck
{
    private readonly IEthereumBlockchainService _ethereum;

    public EthereumRpcHealthCheck(IEthereumBlockchainService ethereum) => _ethereum = ethereum;

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            return await _ethereum.IsHealthyAsync()
                ? HealthCheckResult.Healthy("Ethereum RPC reachable.")
                : HealthCheckResult.Degraded("Ethereum RPC not configured or unreachable (ETH balances degrade to 0).");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Degraded("Ethereum RPC probe failed.", ex);
        }
    }
}
