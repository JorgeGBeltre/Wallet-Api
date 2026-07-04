using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using WalletApp.API.HealthChecks;

namespace WalletApp.UnitTests.HealthChecks;

public sealed class MonCashHealthCheckTests
{
    private static MonCashHealthCheck BuildCheck(Dictionary<string, string?> settings)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        return new MonCashHealthCheck(config);
    }

    private static async Task<HealthStatus> RunAsync(MonCashHealthCheck check)
    {
        var result = await check.CheckHealthAsync(new HealthCheckContext());
        return result.Status;
    }

    [Fact]
    public async Task Disabled_ReportsHealthy_EvenWithoutCredentials()
    {
        // A deliberately-disabled optional integration is not a health problem.
        var check = BuildCheck(new() { ["MonCash:Enabled"] = "false" });
        (await RunAsync(check)).Should().Be(HealthStatus.Healthy);
    }

    [Fact]
    public async Task Enabled_WithoutCredentials_ReportsDegraded()
    {
        var check = BuildCheck(new() { ["MonCash:Enabled"] = "true" });
        (await RunAsync(check)).Should().Be(HealthStatus.Degraded);
    }

    [Fact]
    public async Task Enabled_WithRealCredentials_ReportsHealthy()
    {
        var check = BuildCheck(new()
        {
            ["MonCash:Enabled"] = "true",
            ["MonCash:ClientId"] = "real-client-id",
            ["MonCash:ClientSecret"] = "real-client-secret",
        });
        (await RunAsync(check)).Should().Be(HealthStatus.Healthy);
    }

    [Fact]
    public async Task Enabled_WithPlaceholderCredentials_ReportsDegraded()
    {
        var check = BuildCheck(new()
        {
            ["MonCash:Enabled"] = "true",
            ["MonCash:ClientId"] = "placeholder-client-id",
            ["MonCash:ClientSecret"] = "placeholder-secret",
        });
        (await RunAsync(check)).Should().Be(HealthStatus.Degraded);
    }

    [Fact]
    public async Task FlagAbsent_DefaultsToEnabled_DegradedWithoutCreds()
    {
        // Back-compat: no MonCash:Enabled key -> treated as enabled -> Degraded without creds.
        var check = BuildCheck(new());
        (await RunAsync(check)).Should().Be(HealthStatus.Degraded);
    }
}
