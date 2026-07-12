using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Application.Services;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Interfaces;

namespace WalletApp.UnitTests.Wallets;

/// <summary>
/// Pins that SendCryptoAsync persists the dynamically-estimated fee from the chain service
/// (via EstimateFeeAsync) rather than a hardcoded constant.
/// </summary>
public sealed class WalletServiceSendFeeTests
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

    public WalletServiceSendFeeTests()
    {
        _sut = new WalletService(
            _wallets.Object, _txs.Object, _otp.Object, _keyVault.Object,
            _sol.Object, _eth.Object, _btc.Object, _price.Object, _ledger.Object);
    }

    [Fact]
    public async Task SendCrypto_ForSolana_PersistsEstimatedFee_NotHardcodedConstant()
    {
        var wallet = new Wallet
        {
            BlockchainNetwork = "SOL_DEVNET",
            EncryptedPrivateKey = "x"
        };

        _otp.Setup(o => o.VerifyOtpAsync(_userId, OtpPurpose.TransactionConfirm, It.IsAny<string>()))
            .ReturnsAsync(true);
        _wallets.Setup(w => w.GetPrimaryWalletAsync(_userId, "SOL_DEVNET"))
            .ReturnsAsync(wallet);
        _keyVault.Setup(k => k.DecryptPrivateKeyAsync("x"))
            .ReturnsAsync(new byte[] { 1 });
        _sol.Setup(s => s.SendTransactionAsync(It.IsAny<byte[]>(), It.IsAny<string>(), It.IsAny<decimal>()))
            .ReturnsAsync("txhash");
        _sol.Setup(s => s.EstimateFeeAsync())
            .ReturnsAsync(0.0123m);

        Transaction? captured = null;
        _txs.Setup(t => t.AddAsync(It.IsAny<Transaction>()))
            .Callback<Transaction>(t => captured = t)
            .Returns(Task.CompletedTask);

        var request = new SendCryptoRequest("SOL_DEVNET", "DestAddr", 1.5m, "000000");

        var result = await _sut.SendCryptoAsync(_userId, request);

        result.Success.Should().BeTrue();
        captured.Should().NotBeNull();
        captured!.Fee.Should().Be(0.0123m);
    }
}
