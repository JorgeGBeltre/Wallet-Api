using System.Collections.Generic;
using FluentAssertions;
using Microsoft.Extensions.Options;
using WalletApp.Infrastructure.Blockchain;
using Xunit;

namespace WalletApp.UnitTests.Blockchain
{
    public sealed class SolanaTokenBalanceTests
    {
        [Fact]
        public void SumUiAmounts_ReturnsZero_WhenEmpty()
        {
            // Arrange
            var amounts = new List<decimal>();

            // Act
            var result = SolanaBlockchainService.SumUiAmounts(amounts);

            // Assert
            result.Should().Be(0m);
        }

        [Fact]
        public void SumUiAmounts_ReturnsSingleValue_WhenOneAmount()
        {
            // Arrange
            var amounts = new List<decimal> { 12.34m };

            // Act
            var result = SolanaBlockchainService.SumUiAmounts(amounts);

            // Assert
            result.Should().Be(12.34m);
        }

        [Fact]
        public void SumUiAmounts_ReturnsSum_WhenMultipleAmounts()
        {
            // Arrange
            var amounts = new List<decimal> { 1m, 2.5m };

            // Act
            var result = SolanaBlockchainService.SumUiAmounts(amounts);

            // Assert
            result.Should().Be(3.5m);
        }

        [Fact]
        public async System.Threading.Tasks.Task GetTokenBalanceAsync_ReturnsZero_WhenMintEmpty()
        {
            // Arrange: RpcUrl IS configured, so this proves the empty-mint guard
            // short-circuits before any RPC call is attempted (no network access occurs).
            var options = Options.Create(new BlockchainOptions
            {
                Solana = new ChainOptions { Network = "Devnet", RpcUrl = "http://localhost:1" }
            });
            var service = new SolanaBlockchainService(options);

            // Act
            var result = await service.GetTokenBalanceAsync("someOwner", "");

            // Assert
            result.Should().Be(0m);
        }

        [Fact]
        public async System.Threading.Tasks.Task GetTokenBalanceAsync_ReturnsZero_WhenRpcUnconfigured()
        {
            // Arrange: owner and mint are both valid dummy values, but RpcUrl is
            // null/empty, so this proves the unconfigured-RpcUrl guard returns zero.
            var options = Options.Create(new BlockchainOptions());
            var service = new SolanaBlockchainService(options);

            // Act
            var result = await service.GetTokenBalanceAsync("someOwner", "someMint");

            // Assert
            result.Should().Be(0m);
        }

        [Fact]
        public async System.Threading.Tasks.Task GetTokenBalanceAsync_ReturnsZero_WhenOwnerEmpty()
        {
            // Arrange: RpcUrl IS configured and mint is a valid dummy value,
            // so this proves the empty-ownerAddress guard short-circuits before any RPC call.
            var options = Options.Create(new BlockchainOptions
            {
                Solana = new ChainOptions { Network = "Devnet", RpcUrl = "http://localhost:1" }
            });
            var service = new SolanaBlockchainService(options);

            // Act
            var result = await service.GetTokenBalanceAsync("", "someMint");

            // Assert
            result.Should().Be(0m);
        }
    }
}
