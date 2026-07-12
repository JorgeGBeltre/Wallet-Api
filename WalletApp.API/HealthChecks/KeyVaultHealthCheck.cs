using System.Linq;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using WalletApp.Domain.Interfaces;

namespace WalletApp.API.HealthChecks;

/// <summary>
/// Verifies the key vault works by performing an encrypt/decrypt round-trip on a probe value.
/// This is local crypto (no external call), so it is cheap to run on every probe.
/// </summary>
public sealed class KeyVaultHealthCheck : IHealthCheck
{
    private static readonly byte[] Probe = { 0x01, 0x02, 0x03, 0x04 };

    private readonly IKeyVaultService _keyVault;

    public KeyVaultHealthCheck(IKeyVaultService keyVault) => _keyVault = keyVault;

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            var encrypted = await _keyVault.EncryptPrivateKeyAsync(Probe);
            var decrypted = await _keyVault.DecryptPrivateKeyAsync(encrypted);

            return decrypted.SequenceEqual(Probe)
                ? HealthCheckResult.Healthy("Key vault encrypt/decrypt round-trip OK.")
                : HealthCheckResult.Unhealthy("Key vault round-trip produced a mismatch.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Key vault unavailable.", ex);
        }
    }
}
