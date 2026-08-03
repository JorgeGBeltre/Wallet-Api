using System;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Application.Wallets.Commands.SendCrypto;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;
using Xunit;

namespace WalletApp.UnitTests.Wallets;

public class SendCryptoCommandHandlerTests
{
    private readonly Mock<IWalletService> _walletService = new();
    private readonly Mock<IAmlService> _amlService = new();
    private readonly Mock<IAuditLogRepository> _auditLogRepo = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly SendCryptoCommandHandler _sut;

    public SendCryptoCommandHandlerTests()
    {
        _sut = new SendCryptoCommandHandler(
            _walletService.Object,
            _amlService.Object,
            _auditLogRepo.Object,
            _unitOfWork.Object);
    }

    [Fact]
    public async Task Handle_WhenAmlCheckFails_ReturnsFailureAndDoesNotCallWalletService()
    {
        var command = new SendCryptoCommand(
            Guid.NewGuid(),
            "BTC_MAINNET",
            "bc1qtestaddress",
            1.5m,
            "123456");

        _amlService
            .Setup(a => a.ValidateTransactionAsync(command.UserId, command.Amount, command.BlockchainNetwork))
            .ReturnsAsync(Result.Failure(new Error("Aml.TransactionLimitExceeded", "Limit exceeded")));

        var result = await _sut.Handle(command, CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Aml.TransactionLimitExceeded");

        _walletService.Verify(w => w.SendCryptoAsync(It.IsAny<Guid>(), It.IsAny<SendCryptoRequest>()), Times.Never);
        _auditLogRepo.Verify(a => a.AddAsync(It.IsAny<AuditLog>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenAmlCheckSucceeds_CallsWalletServiceAndLogsAudit()
    {
        var userId = Guid.NewGuid();
        var command = new SendCryptoCommand(
            userId,
            "ETH_SEPOLIA",
            "0x1234567890123456789012345678901234567890",
            0.1m,
            "654321");

        _amlService
            .Setup(a => a.ValidateTransactionAsync(userId, command.Amount, command.BlockchainNetwork))
            .ReturnsAsync(Result.Success());

        _walletService
            .Setup(w => w.SendCryptoAsync(userId, It.IsAny<SendCryptoRequest>()))
            .ReturnsAsync(new SendCryptoResponse(true, "0xhash123", null));

        var result = await _sut.Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Success.Should().BeTrue();
        result.Value.TransactionHash.Should().Be("0xhash123");

        _walletService.Verify(w => w.SendCryptoAsync(userId, It.Is<SendCryptoRequest>(r =>
            r.BlockchainNetwork == command.BlockchainNetwork &&
            r.ToAddress == command.ToAddress &&
            r.Amount == command.Amount &&
            r.OtpCode == command.OtpCode)), Times.Once);

        _auditLogRepo.Verify(a => a.AddAsync(It.Is<AuditLog>(l => l.UserId == userId && l.Action == "CRYPTO_SENT")), Times.Once);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }
}
