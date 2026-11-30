using System.Linq;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using WalletApp.Domain.Interfaces;

namespace WalletApp.API.HealthChecks;

/// <summary>
/// Verifies the key vault works by performing an encrypt/decrypt round-trip on a probe value.
/// This is local crypto (no external call), so it is cheap to run on every probe.
/// </summary>
public sealed class KeyVaultHealthCheck : IHealthCheck
{
    private const string CacheKey = "health:keyvault";
    private static readonly byte[] Probe = { 0x01, 0x02, 0x03, 0x04 };
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(15);

    private readonly IKeyVaultService _keyVault;
    private readonly IMemoryCache? _cache;

    public KeyVaultHealthCheck(IKeyVaultService keyVault, IMemoryCache? cache = null)
    {
        _keyVault = keyVault;
        _cache = cache;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        if (_cache is not null && _cache.TryGetValue(CacheKey, out HealthCheckResult cached))
            return cached;

        try
        {
            var encrypted = await _keyVault.EncryptPrivateKeyAsync(Probe);
            var decrypted = await _keyVault.DecryptPrivateKeyAsync(encrypted);

            var res = decrypted.SequenceEqual(Probe)
                ? HealthCheckResult.Healthy("Key vault encrypt/decrypt round-trip OK.")
                : HealthCheckResult.Unhealthy("Key vault round-trip produced a mismatch.");
            _cache?.Set(CacheKey, res, CacheTtl);
            return res;
        }
        catch (Exception ex)
        {
            var unhealthy = HealthCheckResult.Unhealthy("Key vault unavailable.", ex);
            _cache?.Set(CacheKey, unhealthy, CacheTtl);
            return unhealthy;
        }
    }
}
