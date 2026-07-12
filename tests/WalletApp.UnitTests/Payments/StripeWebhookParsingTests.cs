using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using Stripe;
using FluentAssertions;
using WalletApp.Application.DTOs;
using WalletApp.Infrastructure.External.Stripe;
using Xunit;

namespace WalletApp.UnitTests.Payments
{
    public sealed class StripeWebhookParsingTests
    {
        private readonly StripeService _sut;

        public StripeWebhookParsingTests()
        {
            var inMemorySettings = new Dictionary<string, string?>
            {
                { "Stripe:SecretKey", "sk_test_mock" },
                { "Stripe:WebhookSecret", "whsec_mock" }
            };

            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(inMemorySettings)
                .Build();

            var loggerMock = new Mock<ILogger<StripeService>>();

            _sut = new StripeService(configuration, loggerMock.Object);
        }

        private static string PaymentIntentSucceededJson(string paymentIntentId, Guid userId, long amountCents, string currency)
        {
            return $$"""
            {
              "id": "evt_test",
              "object": "event",
              "type": "payment_intent.succeeded",
              "api_version": "{{StripeConfiguration.ApiVersion}}",
              "data": {
                "object": {
                  "id": "{{paymentIntentId}}",
                  "object": "payment_intent",
                  "amount_received": {{amountCents}},
                  "currency": "{{currency.ToLower()}}",
                  "metadata": {
                    "UserId": "{{userId}}"
                  }
                }
              }
            }
            """;
        }

        private static string ChargeRefundedJson(Guid userId, long amountCents, string currency)
        {
            return $$"""
            {
              "id": "evt_test_refund",
              "object": "event",
              "type": "charge.refunded",
              "api_version": "{{StripeConfiguration.ApiVersion}}",
              "data": {
                "object": {
                  "id": "ch_123",
                  "object": "charge",
                  "amount_refunded": {{amountCents}},
                  "currency": "{{currency.ToLower()}}",
                  "payment_intent": "pi_123",
                  "metadata": {
                    "UserId": "{{userId}}"
                  },
                  "refunds": {
                    "object": "list",
                    "data": [
                      {
                        "id": "re_123",
                        "object": "refund"
                      }
                    ]
                  }
                }
              }
            }
            """;
        }

        [Fact]
        public async Task ProcessWebhookAsync_ParsesPaymentIntentSucceeded_AsCredit()
        {
            // Arrange
            var userId = Guid.NewGuid();
            var paymentIntentId = "pi_test_123";
            var json = PaymentIntentSucceededJson(paymentIntentId, userId, 2500, "USD");

            // Act
            var eventResult = await _sut.ProcessWebhookAsync(json, "bypass_signature_for_testing");

            // Assert
            eventResult.Should().NotBeNull();
            eventResult!.EventType.Should().Be("payment_intent.succeeded");
            eventResult.UserId.Should().Be(userId);
            eventResult.Amount.Should().Be(25.00m);
            eventResult.Currency.Should().Be("USD");
            eventResult.SessionId.Should().Be(paymentIntentId);
            eventResult.PaymentIntentId.Should().Be(paymentIntentId);
            eventResult.Reference.Should().Be(paymentIntentId);
            eventResult.Action.Should().Be(StripeLedgerAction.Credit);
        }

        [Fact]
        public async Task ProcessWebhookAsync_ParsesChargeRefunded_AsDebit()
        {
            // Arrange
            var userId = Guid.NewGuid();
            var json = ChargeRefundedJson(userId, 1000, "USD");

            // Act
            var eventResult = await _sut.ProcessWebhookAsync(json, "bypass_signature_for_testing");

            // Assert
            eventResult.Should().NotBeNull();
            eventResult!.EventType.Should().Be("charge.refunded");
            eventResult.UserId.Should().Be(userId);
            eventResult.Amount.Should().Be(10.00m);
            eventResult.Currency.Should().Be("USD");
            eventResult.Reference.Should().Be("re_123");
            eventResult.Action.Should().Be(StripeLedgerAction.Debit);
        }

        [Fact]
        public async Task ProcessWebhookAsync_ReturnsNull_ForInvalidSignature()
        {
            // Arrange
            var json = PaymentIntentSucceededJson("pi_test_123", Guid.NewGuid(), 2500, "USD");

            // Act
            var result = await _sut.ProcessWebhookAsync(json, "invalid_sig");
            result.Should().BeNull();
        }
    }
}
