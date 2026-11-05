using System;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Application.Payments.Commands.ProcessPayment;
using WalletApp.Application.Payments.Commands.TokenizeNfcCard;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Interfaces;
using WalletApp.Domain.Models;
using WalletApp.Infrastructure.Security;
using Xunit;

namespace WalletApp.UnitTests.Payments;

public class NfcPaymentTests
{
    [Theory]
    [InlineData("4111222233334444", "************4444")]
    [InlineData("5500000000000004", "************0004")]
    [InlineData("1234", "1234")]
    [InlineData("", "****")]
    [InlineData(null, "****")]
    public void CardDataMasker_MaskPan_MasksAllExceptLast4Digits(string? pan, string expected)
    {
        var result = CardDataMasker.MaskPan(pan);
        result.Should().Be(expected);
    }

    [Fact]
    public void CardDataMasker_SanitizeForLogging_RemovesCvvAndMasksPan()
    {
        var log = "Card 4111222233334444 with cvv: 123 reading error";
        var sanitized = CardDataMasker.SanitizeForLogging(log);

        sanitized.Should().NotContain("4111222233334444");
        sanitized.Should().NotContain("cvv: 123");
        sanitized.Should().Contain("************4444");
        sanitized.Should().Contain("cvv: ***");
    }

    [Fact]
    public async Task ProcessPaymentCommandHandler_WithExistingIdempotencyKey_ReturnsExistingTransaction()
    {
        var userId = Guid.NewGuid();
        var idempotencyKey = "idem_key_12345";
        var existingTx = new PaymentTransaction
        {
            UserId = userId,
            TransactionReference = "TX-EXISTING-123",
            IdempotencyKey = idempotencyKey,
            Amount = 150.00m,
            Currency = "USD",
            Status = PaymentTransactionStatus.Completed,
            Provider = "Stripe",
            ProviderTransactionId = "pi_123456"
        };

        var txRepoMock = new Mock<IPaymentTransactionRepository>();
        txRepoMock.Setup(r => r.GetByIdempotencyKeyAsync(idempotencyKey))
            .ReturnsAsync(existingTx);

        var paymentProviderMock = new Mock<IPaymentProvider>();
        var unitOfWorkMock = new Mock<IUnitOfWork>();
        var loggerMock = new Mock<ILogger<ProcessPaymentCommandHandler>>();

        var handler = new ProcessPaymentCommandHandler(
            paymentProviderMock.Object,
            txRepoMock.Object,
            unitOfWorkMock.Object,
            loggerMock.Object);

        var command = new ProcessPaymentCommand(
            userId,
            new CreatePaymentRequest
            {
                Amount = 150.00m,
                Currency = "USD",
                PaymentToken = "pm_new_token"
            },
            idempotencyKey);

        var result = await handler.Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.TransactionReference.Should().Be("TX-EXISTING-123");
        result.Value.Status.Should().Be("COMPLETED");
        paymentProviderMock.Verify(p => p.AuthorizeAsync(It.IsAny<PaymentAuthorizationRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ProcessPaymentCommandHandler_WhenTokenBelongsToAnotherUser_ReturnsForbidden()
    {
        var attackerId = Guid.NewGuid();
        var victimId = Guid.NewGuid();

        var txRepoMock = new Mock<IPaymentTransactionRepository>();
        var paymentMethodRepoMock = new Mock<IPaymentMethodRepository>();
        var cardRepoMock = new Mock<ICardRepository>();
        cardRepoMock.Setup(r => r.GetByTokenAsync("pm_victim_card"))
            .ReturnsAsync(new Card { UserId = victimId, CardToken = "pm_victim_card", Last4Digits = "4242" });

        var paymentProviderMock = new Mock<IPaymentProvider>();
        var unitOfWorkMock = new Mock<IUnitOfWork>();
        var loggerMock = new Mock<ILogger<ProcessPaymentCommandHandler>>();

        var handler = new ProcessPaymentCommandHandler(
            paymentProviderMock.Object,
            txRepoMock.Object,
            unitOfWorkMock.Object,
            loggerMock.Object,
            paymentMethodRepoMock.Object,
            cardRepoMock.Object);

        var command = new ProcessPaymentCommand(
            attackerId,
            new CreatePaymentRequest
            {
                Amount = 50.00m,
                Currency = "USD",
                PaymentToken = "pm_victim_card"
            },
            null);

        var result = await handler.Handle(command, CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Payment.Forbidden");
        paymentProviderMock.Verify(p => p.AuthorizeAsync(It.IsAny<PaymentAuthorizationRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ProcessPaymentCommandHandler_SuccessfulAuthorization_UpdatesStatusAndCreditsLedger()
    {
        var userId = Guid.NewGuid();
        var txRepoMock = new Mock<IPaymentTransactionRepository>();
        txRepoMock.Setup(r => r.GetByIdempotencyKeyAsync(It.IsAny<string>()))
            .ReturnsAsync((PaymentTransaction?)null);

        var cardRepoMock = new Mock<ICardRepository>();
        cardRepoMock.Setup(r => r.GetByTokenAsync("tok_visa_nfc"))
            .ReturnsAsync(new Card { UserId = userId, CardToken = "tok_visa_nfc", Last4Digits = "4242" });

        var paymentMethodRepoMock = new Mock<IPaymentMethodRepository>();
        var ledgerMock = new Mock<ILedgerService>();

        var paymentProviderMock = new Mock<IPaymentProvider>();
        paymentProviderMock.Setup(p => p.ProviderName).Returns("Stripe");
        paymentProviderMock.Setup(p => p.AuthorizeAsync(It.IsAny<PaymentAuthorizationRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentAuthorizationResult(
                IsSuccess: true,
                TransactionReference: "TX-TEST-001",
                ProviderTransactionId: "pi_stripe_live_789",
                Amount: 50.00m,
                Currency: "USD",
                Status: PaymentTransactionStatus.Completed,
                Provider: "Stripe"));

        var unitOfWorkMock = new Mock<IUnitOfWork>();
        var loggerMock = new Mock<ILogger<ProcessPaymentCommandHandler>>();

        var handler = new ProcessPaymentCommandHandler(
            paymentProviderMock.Object,
            txRepoMock.Object,
            unitOfWorkMock.Object,
            loggerMock.Object,
            paymentMethodRepoMock.Object,
            cardRepoMock.Object,
            ledgerMock.Object);

        var command = new ProcessPaymentCommand(
            userId,
            new CreatePaymentRequest
            {
                OrderId = "TX-TEST-001",
                Amount = 50.00m,
                Currency = "USD",
                PaymentToken = "tok_visa_nfc"
            },
            null);

        var result = await handler.Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Status.Should().Be("COMPLETED");
        result.Value.ProviderTransactionId.Should().Be("pi_stripe_live_789");
        ledgerMock.Verify(l => l.CreditAsync(
            userId,
            "USD",
            50.00m,
            "CARD_PAYMENT",
            "pi_stripe_live_789",
            It.IsAny<string?>()), Times.Once);
    }

    [Fact]
    public async Task TokenizeNfcCardCommandHandler_Success_CreatesPaymentMethodAndCard()
    {
        var userId = Guid.NewGuid();
        var tokenizationServiceMock = new Mock<ITokenizationService>();
        tokenizationServiceMock.Setup(s => s.TokenizeAsync(It.IsAny<CardTokenizationRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentTokenResult(
                IsSuccess: true,
                PaymentToken: "pm_token_nfc_123",
                Provider: "Stripe",
                Brand: "Visa",
                Last4: "4242",
                ExpirationMonth: "08",
                ExpirationYear: "2028"));

        var paymentMethodRepoMock = new Mock<IPaymentMethodRepository>();
        var cardRepoMock = new Mock<ICardRepository>();
        var unitOfWorkMock = new Mock<IUnitOfWork>();
        var loggerMock = new Mock<ILogger<TokenizeNfcCardCommandHandler>>();

        var handler = new TokenizeNfcCardCommandHandler(
            tokenizationServiceMock.Object,
            paymentMethodRepoMock.Object,
            cardRepoMock.Object,
            unitOfWorkMock.Object,
            loggerMock.Object);

        var req = new TokenizeNfcCardRequest
        {
            CardholderName = "John Doe",
            CardData = new NfcCardDataDto
            {
                Pan = "4242424242424242",
                ExpirationMonth = "08",
                ExpirationYear = "2028",
                Scheme = "Visa",
                Aid = "A0000000031010"
            }
        };

        var command = new TokenizeNfcCardCommand(userId, req, "127.0.0.1");

        var result = await handler.Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.PaymentToken.Should().Be("pm_token_nfc_123");
        result.Value.Last4.Should().Be("4242");
        result.Value.Brand.Should().Be("Visa");
        paymentMethodRepoMock.Verify(r => r.AddAsync(It.IsAny<PaymentMethod>()), Times.Once);
        cardRepoMock.Verify(r => r.AddAsync(It.IsAny<Card>()), Times.Once);
    }
}
