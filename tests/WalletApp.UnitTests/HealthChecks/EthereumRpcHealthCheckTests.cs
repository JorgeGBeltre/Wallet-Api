using Microsoft.Extensions.Diagnostics.HealthChecks;
using WalletApp.API.HealthChecks;
using WalletApp.Application.Interfaces;

namespace WalletApp.UnitTests.HealthChecks;

public sealed class EthereumRpcHealthCheckTests
{
    private static async Task<HealthStatus> RunAsync(Mock<IEthereumBlockchainService> eth)
    {
        var check = new EthereumRpcHealthCheck(eth.Object);
        var result = await check.CheckHealthAsync(new HealthCheckContext());
        return result.Status;
    }

    [Fact]
    public async Task RpcReachable_ReportsHealthy()
    {
        var eth = new Mock<IEthereumBlockchainService>();
        eth.Setup(e => e.IsHealthyAsync()).ReturnsAsync(true);
        (await RunAsync(eth)).Should().Be(HealthStatus.Healthy);
    }

    [Fact]
    public async Task RpcUnconfiguredOrUnreachable_ReportsDegraded_NotUnhealthy()
    {
        // ETH is optional/keyless-degraded on a dev box; it must NOT drag readiness to Unhealthy.
        var eth = new Mock<IEthereumBlockchainService>();
        eth.Setup(e => e.IsHealthyAsync()).ReturnsAsync(false);
        (await RunAsync(eth)).Should().Be(HealthStatus.Degraded);
    }

    [Fact]
    public async Task ProbeThrows_ReportsDegraded_NotUnhealthy()
    {
        var eth = new Mock<IEthereumBlockchainService>();
        eth.Setup(e => e.IsHealthyAsync()).ThrowsAsync(new InvalidOperationException("boom"));
        (await RunAsync(eth)).Should().Be(HealthStatus.Degraded);
    }
}
