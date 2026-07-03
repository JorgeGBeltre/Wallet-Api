using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Application.Services;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Interfaces;

namespace WalletApp.UnitTests.Wallets;

/// <summary>
/// Transaction history previously returned only the user's outgoing transfers. It must also
/// surface incoming transfers (crypto received at one of the user's wallet addresses) and flag
/// each item's direction so the client can label "received" vs "sent".
/// </summary>
public sealed class TransactionHistoryDirectionTests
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

    public TransactionHistoryDirectionTests()
    {
        _sut = new WalletService(
            _wallets.Object, _txs.Object, _otp.Object, _keyVault.Object,
            _sol.Object, _eth.Object, _btc.Object, _price.Object, _ledger.Object);
    }

    [Fact]
    public async Task GetTransactionHistory_IncludesIncomingAndOutgoing_WithDirectionFlagAndOrdering()
    {
        var myWallet = new Wallet
        {
            UserId = _userId,
            BlockchainNetwork = "ETH_SEPOLIA",
            PublicAddress = "0xME"
        };
        var myWalletId = myWallet.Id;

        _wallets.Setup(w => w.GetByUserIdAsync(_userId)).ReturnsAsync(new List<Wallet> { myWallet });

        var older = DateTime.UtcNow.AddMinutes(-10);
        var newer = DateTime.UtcNow;

        var outgoing = new Transaction
        {
            FromWalletId = myWalletId,
            FromWallet = myWallet,
            ToAddress = "0xOTHER",
            Amount = 1.0m,
            Status = TransactionStatus.Confirmed,
            BlockchainNetwork = "ETH_SEPOLIA",
            CreatedAt = older
        };

        var incoming = new Transaction
        {
            FromWalletId = null,
            FromWallet = null,
            ToAddress = "0xME",
            Amount = 2.0m,
            Status = TransactionStatus.Confirmed,
            BlockchainNetwork = "ETH_SEPOLIA",
            CreatedAt = newer
        };

        _txs.Setup(t => t.FindAsync(It.IsAny<System.Linq.Expressions.Expression<Func<Transaction, bool>>>()))
            .ReturnsAsync(new List<Transaction> { outgoing, incoming });

        var result = await _sut.GetTransactionHistoryAsync(_userId, 1, 20);

        result.Items.Should().HaveCount(2);
        result.TotalCount.Should().Be(2);

        // Newest-first ordering.
        result.Items[0].ToAddress.Should().Be("0xME");
        result.Items[0].IsIncoming.Should().BeTrue();

        result.Items[1].ToAddress.Should().Be("0xOTHER");
        result.Items[1].IsIncoming.Should().BeFalse();
    }
}
