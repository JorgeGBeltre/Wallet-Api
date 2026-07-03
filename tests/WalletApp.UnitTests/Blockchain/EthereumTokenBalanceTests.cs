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
        public async System.Threading.Tasks.Task GetTokenBalanceAsync_ReturnsZero_WhenContractEmpty()
        {
            // Arrange
            var options = Options.Create(new BlockchainOptions());
            var service = new EthereumBlockchainService(options);

            // Act
            var result = await service.GetTokenBalanceAsync("0xowner", "", 6);

            // Assert
            result.Should().Be(0m);
        }
    }
}
