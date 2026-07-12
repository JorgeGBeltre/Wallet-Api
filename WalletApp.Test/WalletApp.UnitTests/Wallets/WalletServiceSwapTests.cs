using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Application.Services;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;

namespace WalletApp.UnitTests.Wallets;

/// <summary>
/// Crypto swap has no real DEX integration behind it yet. Prior behavior fabricated a random
/// txHash and persisted a "Confirmed" Transaction row for a swap that never touched a blockchain —
/// fake financial data. These tests pin that the endpoint now fails gracefully instead of lying.
/// </summary>
public sealed class WalletServiceSwapTests
{
    private readonly Mock<IWalletRepository> _wallets = new();
    private readonly Mock<ITransactionRepository> _transactionRepository = new();
    private readonly Mock<IOtpService> _otp = new();
    private readonly Mock<IKeyVaultService> _keyVault = new();
    private readonly Mock<ISolanaBlockchainService> _sol = new();
    private readonly Mock<IEthereumBlockchainService> _eth = new();
    private readonly Mock<IBitcoinBlockchainService> _btc = new();
    private readonly Mock<IPriceOracle> _price = new();
    private readonly Mock<ILedgerService> _ledger = new();
    private readonly WalletService _sut;
    private readonly Guid _userId = Guid.NewGuid();

    public WalletServiceSwapTests()
    {
        _sut = new WalletService(
            _wallets.Object, _transactionRepository.Object, _otp.Object, _keyVault.Object,
            _sol.Object, _eth.Object, _btc.Object, _price.Object, _ledger.Object);
    }

    [Fact]
    public async Task SwapCrypto_DoesNotFabricateTransaction()
    {
        var evmWallet = new Wallet
        {
            UserId = _userId,
            WalletName = "EVM Wallet 01",
            PublicAddress = "0xabc123",
            EncryptedPrivateKey = "encrypted-key",
            BlockchainNetwork = "ETH_SEPOLIA",
            DerivationPath = "m/44'/60'/0'/0/0",
            IsPrimary = true
        };

        _wallets.Setup(w => w.GetByUserIdAsync(_userId))
            .ReturnsAsync(new List<Wallet> { evmWallet });

        var request = new SwapRequest("ETH", "USDC", 1.5m);

        var result = await _sut.SwapCryptoAsync(_userId, request);

        result.Success.Should().BeFalse();
        result.ErrorMessage.Should().Contain("not available");
        _transactionRepository.Verify(r => r.AddAsync(It.IsAny<Transaction>()), Times.Never);
    }
}
