using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Application.Remittance.Commands.ProcessMonCashWebhook;

namespace WalletApp.UnitTests.Remittance;

/// <summary>
/// Covers ProcessMonCashWebhookCommandHandler — the MediatR handler the RemittanceController
/// dispatches to after verifying the MonCash HMAC signature and deserializing the raw body.
/// </summary>
public sealed class ProcessMonCashWebhookCommandHandlerTests
{
    private readonly Mock<IRemittanceService> _remittanceService = new();
    private readonly ProcessMonCashWebhookCommandHandler _sut;

    public ProcessMonCashWebhookCommandHandlerTests()
    {
        _sut = new ProcessMonCashWebhookCommandHandler(_remittanceService.Object);
    }

    [Fact]
    public async Task Handle_SuccessPayload_DelegatesToServiceAndSucceeds()
    {
        // Arrange
        var payload = new MonCashWebhookPayload
        {
            OrderId = "REMIT_ABC123",
            TransactionId = "moncash-txn-1",
            Status = "successful"
        };
        _remittanceService
            .Setup(s => s.ProcessMonCashWebhookAsync(payload.OrderId, payload.TransactionId, payload.Status))
            .ReturnsAsync(true);

        // Act
        var result = await _sut.Handle(new ProcessMonCashWebhookCommand(payload), CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        _remittanceService.Verify(
            s => s.ProcessMonCashWebhookAsync(payload.OrderId, payload.TransactionId, payload.Status), Times.Once);
    }

    [Fact]
    public async Task Handle_FailedPayload_DelegatesToServiceAndSucceeds()
    {
        // Arrange
        var payload = new MonCashWebhookPayload
        {
            OrderId = "REMIT_DEF456",
            TransactionId = "moncash-txn-2",
            Status = "failed"
        };
        _remittanceService
            .Setup(s => s.ProcessMonCashWebhookAsync(payload.OrderId, payload.TransactionId, payload.Status))
            .ReturnsAsync(true);

        // Act
        var result = await _sut.Handle(new ProcessMonCashWebhookCommand(payload), CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Handle_UnknownReference_ReturnsFailureButDoesNotThrow()
    {
        // Arrange — service reports it could not find a matching transaction.
        var payload = new MonCashWebhookPayload
        {
            OrderId = "REMIT_UNKNOWN",
            TransactionId = "moncash-txn-3",
            Status = "successful"
        };
        _remittanceService
            .Setup(s => s.ProcessMonCashWebhookAsync(payload.OrderId, payload.TransactionId, payload.Status))
            .ReturnsAsync(false);

        // Act
        var act = async () => await _sut.Handle(new ProcessMonCashWebhookCommand(payload), CancellationToken.None);

        // Assert — the controller still returns 200 to MonCash; the handler just reports failure.
        var result = await act.Should().NotThrowAsync();
        result.Subject.IsFailure.Should().BeTrue();
        result.Subject.Error.Code.Should().Be("Remittance.MonCashWebhook.NotFound");
    }

    [Fact]
    public async Task Handle_DuplicateWebhookOnFinalTransaction_ServiceNoOpStillReportsSuccess()
    {
        // Arrange — RemittanceService treats an already-final transaction as a no-op and
        // still returns true (found + handled), so the handler must surface success, not retry.
        var payload = new MonCashWebhookPayload
        {
            OrderId = "REMIT_GHI789",
            TransactionId = "moncash-txn-4",
            Status = "successful"
        };
        _remittanceService
            .Setup(s => s.ProcessMonCashWebhookAsync(payload.OrderId, payload.TransactionId, payload.Status))
            .ReturnsAsync(true);

        // Act
        var result = await _sut.Handle(new ProcessMonCashWebhookCommand(payload), CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        _remittanceService.Verify(
            s => s.ProcessMonCashWebhookAsync(payload.OrderId, payload.TransactionId, payload.Status), Times.Once);
    }
}
