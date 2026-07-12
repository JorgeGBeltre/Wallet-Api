using System.Numerics;
using FluentAssertions;
using Microsoft.Extensions.Options;
using WalletApp.Infrastructure.Blockchain;
using Xunit;

namespace WalletApp.UnitTests.Blockchain
{
    public sealed class EthereumTokenBalanceTests
    {
        [Theory]
        [InlineData(12_340_000, 6, 12.34)]
        [InlineData(0, 6, 0)]
        [InlineData(1_000_000, 6, 1)]
        public void ScaleFromBaseUnits_ScalesCorrectly(long raw, int decimals, double expected)
        {
            // Arrange
            var rawValue = new BigInteger(raw);

            // Act
            var result = EthereumBlockchainService.ScaleFromBaseUnits(rawValue, decimals);

            // Assert
            result.Should().Be((decimal)expected);
        }

        [Fact]
        public async System.Threading.Tasks.Task IsHealthyAsync_ReturnsFalse_WhenRpcUnconfigured()
        {
            // Empty/unset RpcUrl short-circuits to false before any RPC call (no network).
            var service = new EthereumBlockchainService(Options.Create(new BlockchainOptions()));

            (await service.IsHealthyAsync()).Should().BeFalse();
        }

        [Fact]
        public async System.Threading.Tasks.Task IsHealthyAsync_ReturnsFalse_WhenRpcIsSamplePlaceholder()
        {
            // The documented appsettings placeholder must be treated as "not connected" (no network).
            var options = Options.Create(new BlockchainOptions
            {
                Ethereum = new ChainOptions
                {
                    Network = "Sepolia",
                    RpcUrl = "https://sepolia.infura.io/v3/your-api-key"
                }
            });
            var service = new EthereumBlockchainService(options);

            (await service.IsHealthyAsync()).Should().BeFalse();
        }

        [Fact]
        public async System.Threading.Tasks.Task GetTokenBalanceAsync_ReturnsZero_WhenContractEmpty()
        {
            // Arrange: RpcUrl IS configured, so this proves the empty-tokenContract guard
            // short-circuits before any RPC call is attempted (no network access occurs).
            var options = Options.Create(new BlockchainOptions
            {
                Ethereum = new ChainOptions { Network = "Sepolia", RpcUrl = "http://localhost:1" }
            });
            var service = new EthereumBlockchainService(options);

            // Act
            var result = await service.GetTokenBalanceAsync("0xowner", "", 6);

            // Assert
            result.Should().Be(0m);
        }

        [Fact]
        public async System.Threading.Tasks.Task GetTokenBalanceAsync_ReturnsZero_WhenRpcUnconfigured()
        {
            // Arrange: owner and contract are both valid dummy values, but RpcUrl is
            // null/empty, so this proves the unconfigured-RpcUrl guard returns zero.
            var options = Options.Create(new BlockchainOptions());
            var service = new EthereumBlockchainService(options);

            // Act
            var result = await service.GetTokenBalanceAsync("0xowner", "0xcontract", 6);

            // Assert
            result.Should().Be(0m);
        }

        [Fact]
        public async System.Threading.Tasks.Task GetTokenBalanceAsync_ReturnsZero_WhenOwnerEmpty()
        {
            // Arrange: RpcUrl IS configured and tokenContract is a valid dummy value,
            // so this proves the empty-ownerAddress guard short-circuits before any RPC call.
            var options = Options.Create(new BlockchainOptions
            {
                Ethereum = new ChainOptions { Network = "Sepolia", RpcUrl = "http://localhost:1" }
            });
            var service = new EthereumBlockchainService(options);

            // Act
            var result = await service.GetTokenBalanceAsync("", "0xcontract", 6);

            // Assert
            result.Should().Be(0m);
        }
    }
}
