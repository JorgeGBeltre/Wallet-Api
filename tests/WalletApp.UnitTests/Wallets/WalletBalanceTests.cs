using WalletApp.Application.Interfaces;
using WalletApp.Application.Services;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;

namespace WalletApp.UnitTests.Wallets;

/// <summary>
/// GetBalancesAsync previously fabricated the USDC balance under the Ethereum wallet with a
/// hardcoded ternary (500 for one magic address, 50 for everyone else). These tests pin that
/// the USDC amount now comes from the real chain-service query, and that a degraded/zero
/// result from that query is surfaced honestly as 0 rather than a fabricated number.
/// </summary>
public sealed class WalletBalanceTests
{
    private readonly Mock<IWalletRepository> _wallets = new();
    private readonly Mock<ITransactionRepository> _txs = new();
    private readonly Mock<IOtpService> _otp = new();
    private readonly Mock<IKeyVaultService> _keyVault = new();
    private readonly Mock<ISolanaBlockchainService> _sol = new();
    private readonly Mock<IEthereumBlockchainService> _eth = new();
    private readonly Mock<IBitcoinBlockchainService> _btc = new();
    private readonly Mock<IPriceOracle> _price = new();
    private readonly Mock<ILedgerService> _ledger = new();
    private readonly WalletService _sut;
    private readonly Guid _userId = Guid.NewGuid();

    public WalletBalanceTests()
    {
        _sut = new WalletService(
            _wallets.Object, _txs.Object, _otp.Object, _keyVault.Object,
            _sol.Object, _eth.Object, _btc.Object, _price.Object, _ledger.Object);
    }

    private void SetupCommonDefaults()
    {
        _ledger.Setup(l => l.GetBalanceAsync(_userId, "USD")).ReturnsAsync(0m);
        _price.Setup(p => p.GetUsdPricesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, decimal>
            {
                ["USDC"] = 1m,
                ["ETH"] = 0m,
                ["BTC"] = 0m,
                ["SOL"] = 0m
            });
    }

    [Fact]
    public async Task GetBalancesAsync_EthWallet_UsesRealUsdcBalance_NotHardcodedValue()
    {
        // Arrange
        SetupCommonDefaults();
        var wallet = new Wallet { BlockchainNetwork = "ETH_SEPOLIA", PublicAddress = "0xabc" };
        _wallets.Setup(w => w.GetByUserIdAsync(_userId)).ReturnsAsync(new List<Wallet> { wallet });
        _eth.Setup(e => e.GetBalanceAsync("0xabc")).ReturnsAsync(0m);
        _eth.Setup(e => e.GetUsdcBalanceAsync("0xabc")).ReturnsAsync(12.34m);

        // Act
        var res = await _sut.GetBalancesAsync(_userId);

        // Assert: the real chain-queried amount is surfaced, not the old fabricated 500/50.
        var usdc = res.Assets.Single(a => a.Symbol == "USDC");
        usdc.Balance.Should().Be(12.34m);
        usdc.Balance.Should().NotBe(500.00m);
        usdc.Balance.Should().NotBe(50.00m);
    }

    [Fact]
    public async Task GetBalancesAsync_EthWallet_DegradedUsdcQuery_SurfacesZero_NotFabricatedValue()
    {
        // Arrange: the interface contract guarantees GetUsdcBalanceAsync never throws — it degrades
        // to 0 internally (same pattern as GetTokenBalanceAsync). We assert WalletService honestly
        // passes that degraded zero through instead of substituting any fabricated fallback number.
        SetupCommonDefaults();
        var wallet = new Wallet { BlockchainNetwork = "ETH_SEPOLIA", PublicAddress = "0xabc" };
        _wallets.Setup(w => w.GetByUserIdAsync(_userId)).ReturnsAsync(new List<Wallet> { wallet });
        _eth.Setup(e => e.GetBalanceAsync("0xabc")).ReturnsAsync(0m);
        _eth.Setup(e => e.GetUsdcBalanceAsync("0xabc")).ReturnsAsync(0m);

        // Act
        var res = await _sut.GetBalancesAsync(_userId);

        // Assert
        var usdc = res.Assets.Single(a => a.Symbol == "USDC");
        usdc.Balance.Should().Be(0m);
    }

    [Fact]
    public async Task GetBalancesAsync_SolWallet_IncludesUsdcAsset_FromRealQuery()
    {
        // Arrange
        SetupCommonDefaults();
        var wallet = new Wallet { BlockchainNetwork = "SOL_DEVNET", PublicAddress = "SolAddr123" };
        _wallets.Setup(w => w.GetByUserIdAsync(_userId)).ReturnsAsync(new List<Wallet> { wallet });
        _sol.Setup(s => s.GetBalanceAsync("SolAddr123")).ReturnsAsync(0m);
        _sol.Setup(s => s.GetUsdcBalanceAsync("SolAddr123")).ReturnsAsync(7.89m);

        // Act
        var res = await _sut.GetBalancesAsync(_userId);

        // Assert
        var usdc = res.Assets.Single(a => a.Symbol == "USDC");
        usdc.Balance.Should().Be(7.89m);
        usdc.PublicAddress.Should().Be("SolAddr123");
    }
}
