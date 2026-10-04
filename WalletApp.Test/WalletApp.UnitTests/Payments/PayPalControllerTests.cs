using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using WalletApp.API.Controllers;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using Xunit;

namespace WalletApp.UnitTests.Payments;

public sealed class PayPalControllerTests
{
    private readonly Mock<IPayPalService> _payPalServiceMock = new();
    private readonly Mock<ILedgerService> _ledgerServiceMock = new();
    private readonly Mock<IPaymentService> _paymentServiceMock = new();

    private PayPalController CreateController(Guid userId)
    {
        var controller = new PayPalController(
            _payPalServiceMock.Object,
            _ledgerServiceMock.Object,
            _paymentServiceMock.Object);

        var claims = new[] { new Claim("sub", userId.ToString()) };
        var identity = new ClaimsIdentity(claims, "TestAuth");
        var principal = new ClaimsPrincipal(identity);

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = principal }
        };

        return controller;
    }

    [Fact]
    public async Task CaptureOrder_WhenUserIsNotOwner_ReturnsForbid()
    {
        // Arrange
        var currentUserId = Guid.NewGuid();
        var legitimateOwnerId = Guid.NewGuid();
        var controller = CreateController(currentUserId);

        var orderId = "PAYPAL-ORDER-123";
        var paymentRecord = new Payment
        {
            UserId = legitimateOwnerId, // belongs to someone else
            OrderId = orderId,
            Provider = "PayPal",
            Amount = 100m,
            Currency = "USD",
            Status = PaymentStatus.Created
        };

        _paymentServiceMock
            .Setup(p => p.GetByOrderIdAsync(orderId))
            .ReturnsAsync(paymentRecord);

        var request = new PayPalCaptureRequest { OrderId = orderId };

        // Act
        var result = await controller.CaptureOrder(request);

        // Assert
        result.Should().BeOfType<ForbidResult>();
        _payPalServiceMock.Verify(p => p.CaptureOrderAsync(It.IsAny<PayPalCaptureRequest>()), Times.Never);
        _ledgerServiceMock.Verify(l => l.CreditAsync(
            It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task CaptureOrder_WhenOrderNotFound_ReturnsNotFound()
    {
        // Arrange
        var currentUserId = Guid.NewGuid();
        var controller = CreateController(currentUserId);
        var orderId = "NONEXISTENT-ORDER";

        _paymentServiceMock
            .Setup(p => p.GetByOrderIdAsync(orderId))
            .ReturnsAsync((Payment?)null);

        var request = new PayPalCaptureRequest { OrderId = orderId };

        // Act
        var result = await controller.CaptureOrder(request);

        // Assert
        result.Should().BeOfType<NotFoundObjectResult>();
        _payPalServiceMock.Verify(p => p.CaptureOrderAsync(It.IsAny<PayPalCaptureRequest>()), Times.Never);
    }

    [Fact]
    public async Task CaptureOrder_WhenOrderBelongsToUser_CapturesAndCredits()
    {
        // Arrange
        var currentUserId = Guid.NewGuid();
        var controller = CreateController(currentUserId);
        var orderId = "LEGIT-ORDER-999";

        var paymentRecord = new Payment
        {
            UserId = currentUserId,
            OrderId = orderId,
            Provider = "PayPal",
            Amount = 50m,
            Currency = "USD",
            Status = PaymentStatus.Created
        };

        _paymentServiceMock
            .Setup(p => p.GetByOrderIdAsync(orderId))
            .ReturnsAsync(paymentRecord);

        var captureResult = new PayPalCaptureResponse
        {
            Success = true,
            Status = "COMPLETED",
            TransactionId = "CAPTURE-TX-777",
            Amount = 50m,
            Currency = "USD"
        };

        _payPalServiceMock
            .Setup(p => p.CaptureOrderAsync(It.IsAny<PayPalCaptureRequest>()))
            .ReturnsAsync(captureResult);

        var request = new PayPalCaptureRequest { OrderId = orderId };

        // Act
        var result = await controller.CaptureOrder(request);

        // Assert
        var okResult = result.Should().BeOfType<OkObjectResult>().Subject;
        okResult.Value.Should().Be(captureResult);

        _ledgerServiceMock.Verify(l => l.CreditAsync(
            currentUserId, "USD", 50m, "PAYPAL_TOPUP", "CAPTURE-TX-777", "PayPal top-up"), Times.Once);

        _paymentServiceMock.Verify(p => p.RecordCaptureCompletedAsync(orderId, "CAPTURE-TX-777"), Times.Once);
    }
}
