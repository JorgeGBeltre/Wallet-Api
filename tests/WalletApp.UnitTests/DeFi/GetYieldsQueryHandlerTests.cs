using WalletApp.Application.DeFi.Queries.GetYields;
using WalletApp.Application.Interfaces;

namespace WalletApp.UnitTests.DeFi;

public sealed class GetYieldsQueryHandlerTests
{
    [Fact]
    public async Task Handle_MapsYieldPoolsToYieldDtos_PreservingAllFields()
    {
        var feed = new Mock<IYieldFeed>();
        feed.Setup(f => f.GetTopYieldsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<YieldPool>
            {
                new("lido", "STETH", 3.25m, "Ethereum"),
                new("aave-v3", "USDC", 5.10m, "Ethereum"),
            });
        var handler = new GetYieldsQueryHandler(feed.Object);

        var result = await handler.Handle(new GetYieldsQuery(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().HaveCount(2);
        result.Value.Should().ContainSingle(y =>
            y.Project == "lido" && y.Symbol == "STETH" && y.Apy == 3.25m && y.Chain == "Ethereum");
        result.Value.Should().ContainSingle(y =>
            y.Project == "aave-v3" && y.Symbol == "USDC" && y.Apy == 5.10m && y.Chain == "Ethereum");
    }
}
