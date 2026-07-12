using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Application.Services;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Interfaces;

namespace WalletApp.UnitTests.Wallets;

/// <summary>
/// The crypto send is protected against replay/double-charge by its single-use OTP: the OTP is
/// consumed on first verification (see OtpService) so a retried send cannot re-verify it. These
/// tests pin the guard that an invalid/used OTP neither broadcasts a transaction nor persists one.
/// </summary>
public sealed class WalletServiceSendTests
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

    public WalletServiceSendTests()
    {
        _sut = new WalletService(
            _wallets.Object, _txs.Object, _otp.Object, _keyVault.Object,
            _sol.Object, _eth.Object, _btc.Object, _price.Object, _ledger.Object);
    }

    [Fact]
    public async Task SendCrypto_WithInvalidOrUsedOtp_DoesNotBroadcastOrPersist()
    {
        // An already-used OTP can no longer be verified → VerifyOtpAsync returns false.
        _otp.Setup(o => o.VerifyOtpAsync(_userId, OtpPurpose.TransactionConfirm, It.IsAny<string>()))
            .ReturnsAsync(false);

        var request = new SendCryptoRequest("SOL_DEVNET", "DestAddr", 1.5m, "000000");

        var result = await _sut.SendCryptoAsync(_userId, request);

        result.Success.Should().BeFalse();
        _sol.Verify(s => s.SendTransactionAsync(It.IsAny<byte[]>(), It.IsAny<string>(), It.IsAny<decimal>()), Times.Never);
        _txs.Verify(t => t.AddAsync(It.IsAny<Transaction>()), Times.Never);
    }
}
