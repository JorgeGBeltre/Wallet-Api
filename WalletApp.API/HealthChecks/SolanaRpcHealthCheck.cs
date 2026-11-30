using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using WalletApp.Application.Interfaces;

namespace WalletApp.API.HealthChecks;

/// <summary>Readiness check that probes the configured Solana RPC node.</summary>
public sealed class SolanaRpcHealthCheck : IHealthCheck
{
    private const string CacheKey = "health:solana_rpc";
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(15);

    private readonly ISolanaBlockchainService _solana;
    private readonly IMemoryCache? _cache;

    public SolanaRpcHealthCheck(ISolanaBlockchainService solana, IMemoryCache? cache = null)
    {
        _solana = solana;
        _cache = cache;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        if (_cache is not null && _cache.TryGetValue(CacheKey, out HealthCheckResult cached))
            return cached;

        try
        {
            var healthy = await _solana.IsHealthyAsync();
            var res = healthy
                ? HealthCheckResult.Healthy("Solana RPC reachable.")
                : HealthCheckResult.Unhealthy("Solana RPC reported unhealthy.");
            _cache?.Set(CacheKey, res, CacheTtl);
            return res;
        }
        catch (Exception ex)
        {
            var unhealthy = HealthCheckResult.Unhealthy("Solana RPC probe failed.", ex);
            _cache?.Set(CacheKey, unhealthy, CacheTtl);
            return unhealthy;
        }
    }
}
