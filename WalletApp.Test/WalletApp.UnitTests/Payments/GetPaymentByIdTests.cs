using System;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using WalletApp.Application.Payments.Queries.GetPaymentById;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Interfaces;
using Xunit;

namespace WalletApp.UnitTests.Payments;

public sealed class GetPaymentByIdTests
{
    private readonly Mock<IPaymentTransactionRepository> _repo = new();
    private readonly GetPaymentByIdQueryHandler _handler;

    public GetPaymentByIdTests()
    {
        _handler = new GetPaymentByIdQueryHandler(_repo.Object);
    }

    [Fact]
    public async Task Handle_WhenPaymentBelongsToUser_ReturnsSuccess()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var payment = new PaymentTransaction
        {
            UserId = userId,
            Amount = 150.00m,
            Currency = "USD",
            Status = PaymentTransactionStatus.Completed,
            Provider = "Stripe",
            TransactionReference = "TX-12345"
        };
        var paymentId = payment.Id;

        _repo.Setup(r => r.GetByIdAsync(paymentId)).ReturnsAsync(payment);

        var query = new GetPaymentByIdQuery(UserId: userId, PaymentId: paymentId, IsAdmin: false);

        // Act
        var result = await _handler.Handle(query, CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().NotBeNull();
        result.Value.Id.Should().Be(paymentId);
        result.Value.Amount.Should().Be(150.00m);
    }

    [Fact]
    public async Task Handle_WhenPaymentBelongsToAnotherUser_AndCallerIsNotAdmin_ReturnsNotFound_PreventingIdor()
    {
        // Arrange
        var ownerUserId = Guid.NewGuid();
        var attackerUserId = Guid.NewGuid();
        var payment = new PaymentTransaction
        {
            UserId = ownerUserId,
            Amount = 500.00m,
            Currency = "USD",
            Status = PaymentTransactionStatus.Completed,
            Provider = "Stripe",
            TransactionReference = "TX-SENSITIVE"
        };
        var paymentId = payment.Id;

        _repo.Setup(r => r.GetByIdAsync(paymentId)).ReturnsAsync(payment);

        var query = new GetPaymentByIdQuery(UserId: attackerUserId, PaymentId: paymentId, IsAdmin: false);

        // Act
        var result = await _handler.Handle(query, CancellationToken.None);

        // Assert (BOLA/IDOR prevented: returns NotFound rather than data or Unauthorized)
        result.IsSuccess.Should().BeFalse();
        result.Error.Code.Should().Be("Payment.NotFound");
    }

    [Fact]
    public async Task Handle_WhenPaymentBelongsToAnotherUser_AndCallerIsAdmin_ReturnsSuccess()
    {
        // Arrange
        var ownerUserId = Guid.NewGuid();
        var adminUserId = Guid.NewGuid();
        var payment = new PaymentTransaction
        {
            UserId = ownerUserId,
            Amount = 99.99m,
            Currency = "USD",
            Status = PaymentTransactionStatus.Completed,
            Provider = "PayPal",
            TransactionReference = "TX-ADMIN-VIEW"
        };
        var paymentId = payment.Id;

        _repo.Setup(r => r.GetByIdAsync(paymentId)).ReturnsAsync(payment);

        var query = new GetPaymentByIdQuery(UserId: adminUserId, PaymentId: paymentId, IsAdmin: true);

        // Act
        var result = await _handler.Handle(query, CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().NotBeNull();
        result.Value.Id.Should().Be(paymentId);
    }

    [Fact]
    public async Task Handle_WhenPaymentDoesNotExist_ReturnsNotFound()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var paymentId = Guid.NewGuid();

        _repo.Setup(r => r.GetByIdAsync(paymentId)).ReturnsAsync((PaymentTransaction?)null);

        var query = new GetPaymentByIdQuery(UserId: userId, PaymentId: paymentId, IsAdmin: false);

        // Act
        var result = await _handler.Handle(query, CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.Error.Code.Should().Be("Payment.NotFound");
    }
}
