using Microsoft.Extensions.Diagnostics.HealthChecks;
using StackExchange.Redis;

namespace WalletApp.API.HealthChecks;

/// <summary>
/// Readiness check that pings Redis using the configured connection string.
/// A single multiplexer is reused across probes.
/// </summary>
public sealed class RedisHealthCheck : IHealthCheck
{
    private readonly string _connectionString;
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static IConnectionMultiplexer? _multiplexer;

    public RedisHealthCheck(string connectionString) => _connectionString = connectionString;

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            var mux = await GetMultiplexerAsync();
            var latency = await mux.GetDatabase().PingAsync();
            return HealthCheckResult.Healthy($"Redis reachable ({latency.TotalMilliseconds:F0} ms).");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Redis unreachable.", ex);
        }
    }

    private async Task<IConnectionMultiplexer> GetMultiplexerAsync()
    {
        if (_multiplexer is { IsConnected: true })
            return _multiplexer;

        await Gate.WaitAsync();
        try
        {
            if (_multiplexer is not { IsConnected: true })
                _multiplexer = await ConnectionMultiplexer.ConnectAsync(_connectionString);
            return _multiplexer;
        }
        finally
        {
            Gate.Release();
        }
    }
}
