using WalletApp.Application.Interfaces;
using WalletApp.Application.Services;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Interfaces;

namespace WalletApp.UnitTests.Remittance;

/// <summary>
/// Covers RemittanceService.ProcessMonCashWebhookAsync — the settlement logic invoked by the
/// MonCash webhook after the controller has verified the HMAC signature and dispatched the
/// ProcessMonCashWebhookCommand.
/// </summary>
public sealed class ProcessMonCashWebhookServiceTests
{
    private readonly Mock<IWalletRepository> _walletRepository = new();
    private readonly Mock<ITransactionRepository> _transactionRepository = new();
    private readonly Mock<IOtpService> _otpService = new();
    private readonly Mock<IMonCashClient> _monCashClient = new();
    private readonly Mock<Microsoft.Extensions.Configuration.IConfiguration> _config = new();
    private readonly Mock<IAmlService> _amlService = new();
    private readonly Mock<IAuditLogRepository> _auditLogRepository = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly RemittanceService _sut;

    public ProcessMonCashWebhookServiceTests()
    {
        _amlService
            .Setup(a => a.ValidateTransactionAsync(It.IsAny<Guid>(), It.IsAny<decimal>(), It.IsAny<string?>()))
            .ReturnsAsync(WalletApp.Shared.Result.Success());

        _sut = new RemittanceService(
            _walletRepository.Object,
            _transactionRepository.Object,
            _otpService.Object,
            _monCashClient.Object,
            _config.Object,
            _amlService.Object,
            _auditLogRepository.Object,
            _unitOfWork.Object);
    }

    private static Transaction CreatePendingTransaction(string orderId, string monCashToken)
    {
        return new Transaction
        {
            FromWalletId = Guid.NewGuid(),
            ToAddress = "+50912345678",
            Amount = 101.5m,
            Fee = 1.5m,
            BlockchainTxHash = "0x" + Guid.NewGuid().ToString("N"),
            Status = TransactionStatus.Pending,
            BlockchainNetwork = "N/A",
            MonCashReference = monCashToken,
            MonCashStatus = "PENDING",
            HtgAmount = 13000m,
            ExchangeRate = 132.45m,
            Metadata = $"{{\"destination_phone\":\"+50912345678\",\"order_id\":\"{orderId}\",\"fees_usdc\":1.5}}"
        };
    }

    [Fact]
    public async Task SuccessPayload_SetsMatchingTransactionToSuccessful()
    {
        // Arrange
        var orderId = "REMIT_ABC123";
        var tx = CreatePendingTransaction(orderId, "moncash-token-1");
        _transactionRepository.Setup(r => r.FindAsync(It.IsAny<System.Linq.Expressions.Expression<Func<Transaction, bool>>>()))
            .ReturnsAsync(new List<Transaction> { tx });

        // Act
        var result = await _sut.ProcessMonCashWebhookAsync(orderId, "moncash-txn-1", "successful");

        // Assert
        result.Should().BeTrue();
        tx.MonCashStatus.Should().Be("SUCCESSFUL");
        tx.Status.Should().Be(TransactionStatus.Confirmed);
        tx.ConfirmedAt.Should().NotBeNull();
        tx.Confirmations.Should().Be(1);
        _transactionRepository.Verify(r => r.Update(tx), Times.Once);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task FailedPayload_SetsMatchingTransactionToFailed()
    {
        // Arrange
        var orderId = "REMIT_DEF456";
        var tx = CreatePendingTransaction(orderId, "moncash-token-2");
        _transactionRepository.Setup(r => r.FindAsync(It.IsAny<System.Linq.Expressions.Expression<Func<Transaction, bool>>>()))
            .ReturnsAsync(new List<Transaction> { tx });

        // Act
        var result = await _sut.ProcessMonCashWebhookAsync(orderId, "moncash-txn-2", "failed");

        // Assert
        result.Should().BeTrue();
        tx.MonCashStatus.Should().Be("FAILED");
        tx.Status.Should().Be(TransactionStatus.Failed);
        tx.ConfirmedAt.Should().BeNull();
        _transactionRepository.Verify(r => r.Update(tx), Times.Once);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UnknownReference_ReturnsFalseWithoutThrowing()
    {
        // Arrange — no transaction has this order id in its metadata.
        _transactionRepository.Setup(r => r.FindAsync(It.IsAny<System.Linq.Expressions.Expression<Func<Transaction, bool>>>()))
            .ReturnsAsync(new List<Transaction>());

        // Act
        var act = async () => await _sut.ProcessMonCashWebhookAsync("REMIT_UNKNOWN", "moncash-txn-3", "successful");

        // Assert
        var result = await act.Should().NotThrowAsync();
        result.Subject.Should().BeFalse();
        _transactionRepository.Verify(r => r.Update(It.IsAny<Transaction>()), Times.Never);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task DuplicateWebhook_OnAlreadySuccessfulTransaction_IsNoOp()
    {
        // Arrange — transaction already settled by a prior webhook delivery.
        var orderId = "REMIT_GHI789";
        var tx = CreatePendingTransaction(orderId, "moncash-token-4");
        tx.MonCashStatus = "SUCCESSFUL";
        tx.Status = TransactionStatus.Confirmed;
        tx.ConfirmedAt = DateTime.UtcNow.AddMinutes(-5);
        tx.Confirmations = 1;
        var confirmedAtBefore = tx.ConfirmedAt;

        _transactionRepository.Setup(r => r.FindAsync(It.IsAny<System.Linq.Expressions.Expression<Func<Transaction, bool>>>()))
            .ReturnsAsync(new List<Transaction> { tx });

        // Act — a redelivered "successful" webhook must not re-touch the transaction.
        var result = await _sut.ProcessMonCashWebhookAsync(orderId, "moncash-txn-4", "successful");

        // Assert
        result.Should().BeTrue();
        tx.MonCashStatus.Should().Be("SUCCESSFUL");
        tx.ConfirmedAt.Should().Be(confirmedAtBefore);
        _transactionRepository.Verify(r => r.Update(It.IsAny<Transaction>()), Times.Never);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task DuplicateWebhook_OnAlreadyFailedTransaction_IsNoOp_EvenIfLaterReportedSuccessful()
    {
        // Arrange — a final FAILED transaction must never flip to SUCCESSFUL on a later retry.
        var orderId = "REMIT_JKL012";
        var tx = CreatePendingTransaction(orderId, "moncash-token-5");
        tx.MonCashStatus = "FAILED";
        tx.Status = TransactionStatus.Failed;

        _transactionRepository.Setup(r => r.FindAsync(It.IsAny<System.Linq.Expressions.Expression<Func<Transaction, bool>>>()))
            .ReturnsAsync(new List<Transaction> { tx });

        // Act
        var result = await _sut.ProcessMonCashWebhookAsync(orderId, "moncash-txn-5", "successful");

        // Assert
        result.Should().BeTrue();
        tx.MonCashStatus.Should().Be("FAILED");
        tx.Status.Should().Be(TransactionStatus.Failed);
        _transactionRepository.Verify(r => r.Update(It.IsAny<Transaction>()), Times.Never);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}
