using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using WalletApp.Application.DTOs;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;
using WalletApp.Infrastructure.Data;
using WalletApp.Infrastructure.External.Swapped;
using Xunit;

namespace WalletApp.UnitTests.Payments
{
    public sealed class SwappedServiceTests
    {
        private readonly SwappedService _sut;
        private readonly Mock<IWalletRepository> _walletRepoMock;
        private const string SecretKey = "sk_test_mock_secret_key";
        private const string ApiKey = "pk_test_mock_public_key";

        public SwappedServiceTests()
        {
            var inMemorySettings = new Dictionary<string, string?>
            {
                { "Swapped:ApiKey", ApiKey },
                { "Swapped:SecretKey", SecretKey },
                { "Swapped:WidgetBaseUrl", "https://widget.swapped.com" },
                { "Swapped:ApiBaseUrl", "https://widget.swapped.com/api/v1/merchant" }
            };

            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(inMemorySettings)
                .Build();

            _walletRepoMock = new Mock<IWalletRepository>();
            _walletRepoMock.Setup(r => r.GetByUserIdAsync(It.IsAny<Guid>()))
                .ReturnsAsync(new List<Wallet>());

            var loggerMock = new Mock<ILogger<SwappedService>>();
            var httpClient = new HttpClient();

            _sut = new SwappedService(configuration, httpClient, _walletRepoMock.Object, loggerMock.Object);
        }

        [Fact]
        public async Task GetOnrampWidgetUrlAsync_GeneratesValidSignedUrl()
        {
            // Arrange
            var userId = Guid.NewGuid();
            var email = "user@example.com";
            var request = new SwappedGetWidgetUrlRequest
            {
                CurrencyCode = "ETH",
                WalletAddress = "0x1234567890123456789012345678901234567890",
                BaseCurrencyCode = "USD",
                BaseCurrencyAmount = 150m
            };

            // Act
            var result = await _sut.GetOnrampWidgetUrlAsync(userId, email, request);

            // Assert
            result.Should().NotBeNull();
            result.ApiKey.Should().Be(ApiKey);
            result.Signature.Should().NotBeNullOrEmpty();
            result.Url.Should().StartWith("https://widget.swapped.com/?");
            result.Url.Should().Contain($"apiKey={ApiKey}");
            result.Url.Should().Contain("currencyCode=ETH");
            result.Url.Should().Contain("walletAddress=0x1234567890123456789012345678901234567890");
            result.Url.Should().Contain("signature=");
        }

        [Fact]
        public async Task GetOfframpWidgetUrlAsync_GeneratesValidSignedUrl()
        {
            // Arrange
            var userId = Guid.NewGuid();
            var email = "user@example.com";
            var request = new SwappedGetOfframpWidgetUrlRequest
            {
                CryptoCurrencyCode = "BTC",
                FiatCurrencyCode = "USD"
            };

            // Act
            var result = await _sut.GetOfframpWidgetUrlAsync(userId, email, request);

            // Assert
            result.Should().NotBeNull();
            result.ApiKey.Should().Be(ApiKey);
            result.Signature.Should().NotBeNullOrEmpty();
            result.Url.Should().StartWith("https://widget.swapped.com/sell?");
            result.Url.Should().Contain($"apiKey={ApiKey}");
            result.Url.Should().Contain("currencyCode=BTC");
            result.Url.Should().Contain("fiatCurrencyCode=USD");
            result.Url.Should().Contain("signature=");
        }

        [Fact]
        public async Task ProcessWebhookAsync_WithValidSignature_ParsesCompletedOrder()
        {
            // Arrange
            var userId = Guid.NewGuid();
            var json = $$"""
            {
              "order_id": "9fcc45a5-4def-4953-9bd8-9ff75d9aaa9c",
              "order_crypto_amount": 0.070175,
              "order_crypto": "ETH",
              "order_status": "order_completed",
              "order_crypto_address": "0x1234567890123456789012345678901234567890",
              "external_customer_id": "{{userId}}",
              "order_amount_usd": 25.00,
              "network": "ethereum"
            }
            """;

            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(SecretKey));
            var validSignature = Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes(json)));

            // Act
            var result = await _sut.ProcessWebhookAsync(json, validSignature);

            // Assert
            result.Should().NotBeNull();
            result!.EventType.Should().Be("order_completed");
            result.UserId.Should().Be(userId);
            result.Amount.Should().Be(25.00m);
            result.OrderId.Should().Be("9fcc45a5-4def-4953-9bd8-9ff75d9aaa9c");
            result.Action.Should().Be(SwappedLedgerAction.Credit);
        }

        [Fact]
        public async Task ProcessWebhookAsync_WithInvalidSignature_ThrowsUnauthorized()
        {
            // Arrange
            var json = """{ "order_id": "test", "order_status": "order_completed" }""";

            // Act & Assert
            var act = async () => await _sut.ProcessWebhookAsync(json, "invalid_sig_12345");
            await act.Should().ThrowAsync<UnauthorizedAccessException>();
        }
    }
}
