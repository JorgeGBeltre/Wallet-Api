using Microsoft.Extensions.Caching.Memory;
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
    private const string CacheKey = "health:ethereum_rpc";
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(15);

    private readonly IEthereumBlockchainService _ethereum;
    private readonly IMemoryCache? _cache;

    public EthereumRpcHealthCheck(IEthereumBlockchainService ethereum, IMemoryCache? cache = null)
    {
        _ethereum = ethereum;
        _cache = cache;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        if (_cache is not null && _cache.TryGetValue(CacheKey, out HealthCheckResult cached))
            return cached;

        try
        {
            var res = await _ethereum.IsHealthyAsync()
                ? HealthCheckResult.Healthy("Ethereum RPC reachable.")
                : HealthCheckResult.Degraded("Ethereum RPC not configured or unreachable (ETH balances degrade to 0).");
            _cache?.Set(CacheKey, res, CacheTtl);
            return res;
        }
        catch (Exception ex)
        {
            var degraded = HealthCheckResult.Degraded("Ethereum RPC probe failed.", ex);
            _cache?.Set(CacheKey, degraded, CacheTtl);
            return degraded;
        }
    }
}
