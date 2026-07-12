using WalletApp.Application.Interfaces;
using WalletApp.Application.Wallets.Queries.GetPrices;

namespace WalletApp.UnitTests.Wallets;

public sealed class GetPricesQueryHandlerTests
{
    [Fact]
    public async Task Handle_ReturnsAllOraclePrices()
    {
        var oracle = new Mock<IPriceOracle>();
        oracle.Setup(o => o.GetUsdPricesAsync(It.IsAny<CancellationToken>()))
              .ReturnsAsync(new Dictionary<string, decimal> { ["ETH"] = 3120.50m, ["BTC"] = 92450m });
        var handler = new GetPricesQueryHandler(oracle.Object);

        var result = await handler.Handle(new GetPricesQuery(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().ContainSingle(p => p.Symbol == "ETH" && p.UsdPrice == 3120.50m);
        result.Value.Should().ContainSingle(p => p.Symbol == "BTC" && p.UsdPrice == 92450m);
    }
}
