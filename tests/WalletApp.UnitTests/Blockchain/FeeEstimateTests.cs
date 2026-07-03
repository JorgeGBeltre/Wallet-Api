using System.Net.Http;
using System.Numerics;
using FluentAssertions;
using Microsoft.Extensions.Options;
using WalletApp.Infrastructure.Blockchain;
using Xunit;

namespace WalletApp.UnitTests.Blockchain
{
    /// <summary>
    /// Pins the pure fee-computation helpers and the offline-degradation behavior of each chain
    /// service's EstimateFeeAsync: when RPC is unconfigured (or unreachable), each service must
    /// fall back to the same constants that were previously hardcoded in WalletService, so
    /// behavior is never worse than before and never fabricated beyond a safe fallback.
    /// </summary>
    public sealed class FeeEstimateTests
    {
        [Theory]
        [InlineData(20_000_000_000, 21000, 0.00042)]
        [InlineData(0, 21000, 0)]
        public void ComputeEthFee_ComputesCorrectly(long gasPriceWei, int gasLimit, double expected)
        {
            var result = EthereumBlockchainService.ComputeEthFee(new BigInteger(gasPriceWei), gasLimit);

            result.Should().Be((decimal)expected);
        }

        [Fact]
        public void LamportsToSol_ConvertsBaseFee()
        {
            var result = SolanaBlockchainService.LamportsToSol(5000);

            result.Should().Be(0.000005m);
        }

        [Fact]
        public void ComputeBtcFee_ComputesCorrectly()
        {
            var result = BitcoinBlockchainService.ComputeBtcFee(10m, 140);

            result.Should().Be(0.000014m);
        }

        [Fact]
        public async System.Threading.Tasks.Task Ethereum_EstimateFeeAsync_FallsBackToConstant_WhenRpcUnconfigured()
        {
            // Arrange: RpcUrl is null, so no network call should be attempted.
            var options = Options.Create(new BlockchainOptions());
            var service = new EthereumBlockchainService(options);

            var result = await service.EstimateFeeAsync();

            result.Should().Be(0.00012m);
        }

        [Fact]
        public async System.Threading.Tasks.Task Bitcoin_EstimateFeeAsync_FallsBackToConstant_WhenRpcUnconfigured()
        {
            // Arrange: RpcUrl is null/empty, so the HttpClient must NOT be used to make a request.
            var options = Options.Create(new BlockchainOptions());
            var service = new BitcoinBlockchainService(new HttpClient(), options);

            var result = await service.EstimateFeeAsync();

            result.Should().Be(0.00005m);
        }

        [Fact]
        public async System.Threading.Tasks.Task Solana_EstimateFeeAsync_ReturnsBaseFee()
        {
            var options = Options.Create(new BlockchainOptions());
            var service = new SolanaBlockchainService(options);

            var result = await service.EstimateFeeAsync();

            result.Should().Be(0.000005m);
        }
    }
}
