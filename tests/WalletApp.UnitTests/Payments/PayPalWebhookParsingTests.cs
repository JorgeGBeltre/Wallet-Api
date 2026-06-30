using System.Net.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using WalletApp.Application.DTOs;
using WalletApp.Infrastructure.External.PayPal;

namespace WalletApp.UnitTests.Payments;

public sealed class PayPalWebhookParsingTests
{
    private static IMemoryCache NewCache() => new MemoryCache(new MemoryCacheOptions());

    private readonly PayPalService _sut = new(
        new HttpClient(),
        new ConfigurationBuilder().Build(),
        NewCache(),
        new Mock<ILogger<PayPalService>>().Object);

    private static string EventBody(string eventType, string customId, string resourceId = "RES-123", string value = "25.00", string currency = "USD")
        => $$"""
        {
          "event_type": "{{eventType}}",
          "resource": {
            "id": "{{resourceId}}",
            "custom_id": "{{customId}}",
            "amount": { "value": "{{value}}", "currency_code": "{{currency}}" }
          }
        }
        """;

    private static string CaptureCompletedBody(string customId, string value = "25.00", string currency = "USD")
        => EventBody("PAYMENT.CAPTURE.COMPLETED", customId, "CAP-123", value, currency);

    [Fact]
    public void ParsesCompletedCapture_AsCredit()
    {
        var userId = Guid.NewGuid();

        var evt = _sut.ParsePaymentEvent(CaptureCompletedBody(userId.ToString(), "25.00", "USD"));

        evt.Should().NotBeNull();
        evt!.Action.Should().Be(PayPalLedgerAction.Credit);
        evt.Reference.Should().Be("CAP-123");
        evt.UserId.Should().Be(userId);
        evt.Amount.Should().Be(25.00m);
        evt.Currency.Should().Be("USD");
        evt.EntryType.Should().Be("PAYPAL_TOPUP");
    }

    [Theory]
    [InlineData("PAYMENT.CAPTURE.REFUNDED", "PAYPAL_REFUND")]
    [InlineData("PAYMENT.CAPTURE.REVERSED", "PAYPAL_REVERSAL")]
    public void ParsesRefundAndReversal_AsDebit(string eventType, string expectedEntryType)
    {
        var userId = Guid.NewGuid();

        var evt = _sut.ParsePaymentEvent(EventBody(eventType, userId.ToString(), "REF-999", "10.00"));

        evt.Should().NotBeNull();
        evt!.Action.Should().Be(PayPalLedgerAction.Debit);
        evt.Reference.Should().Be("REF-999");
        evt.UserId.Should().Be(userId);
        evt.Amount.Should().Be(10.00m);
        evt.EntryType.Should().Be(expectedEntryType);
    }

    [Theory]
    [InlineData("PAYMENT.CAPTURE.DENIED")]
    [InlineData("PAYMENT.CAPTURE.PENDING")]
    [InlineData("CHECKOUT.ORDER.APPROVED")]
    public void ReturnsNull_ForEventsThatMoveNoTrackedMoney(string eventType)
    {
        _sut.ParsePaymentEvent(EventBody(eventType, Guid.NewGuid().ToString())).Should().BeNull();
    }

    [Theory]
    [InlineData("")]            // missing
    [InlineData("not-a-guid")]  // unparseable
    [InlineData("00000000-0000-0000-0000-000000000000")] // empty guid
    public void ReturnsNull_WhenCustomIdIsNotAValidUser(string customId)
    {
        _sut.ParsePaymentEvent(CaptureCompletedBody(customId)).Should().BeNull();
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-5.00")]
    public void ReturnsNull_ForNonPositiveAmount(string value)
    {
        _sut.ParsePaymentEvent(CaptureCompletedBody(Guid.NewGuid().ToString(), value)).Should().BeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{ not json")]
    public void ReturnsNull_ForEmptyOrMalformedBody(string body)
    {
        _sut.ParsePaymentEvent(body).Should().BeNull();
    }

    [Fact]
    public async Task VerifyWebhookSignature_FailsClosed_WhenWebhookIdMissing()
    {
        // _sut is built with empty config → no PayPal:WebhookId.
        var headers = new Application.DTOs.PayPalWebhookHeaders("SHA256withRSA", "https://api.paypal.com/cert", "tx-1", "sig", "2026-01-01T00:00:00Z");

        var result = await _sut.VerifyWebhookSignatureAsync(headers, CaptureCompletedBody(Guid.NewGuid().ToString()));

        result.Should().BeFalse();
    }

    [Fact]
    public async Task VerifyWebhookSignature_FailsClosed_WhenTransmissionHeadersMissing()
    {
        var configured = new PayPalService(
            new HttpClient(),
            new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["PayPal:WebhookId"] = "WH-TEST" })
                .Build(),
            NewCache(),
            new Mock<ILogger<PayPalService>>().Object);
        var missing = new Application.DTOs.PayPalWebhookHeaders("SHA256withRSA", "", "", "", "");

        var result = await configured.VerifyWebhookSignatureAsync(missing, CaptureCompletedBody(Guid.NewGuid().ToString()));

        result.Should().BeFalse();
    }
}
