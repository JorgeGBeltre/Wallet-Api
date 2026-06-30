using System.Net.Http;
using Microsoft.Extensions.Configuration;
using WalletApp.Infrastructure.External.PayPal;

namespace WalletApp.UnitTests.Payments;

public sealed class PayPalWebhookParsingTests
{
    private readonly PayPalService _sut =
        new(new HttpClient(), new ConfigurationBuilder().Build());

    private static string CaptureCompletedBody(string customId, string value = "25.00", string currency = "USD")
        => $$"""
        {
          "event_type": "PAYMENT.CAPTURE.COMPLETED",
          "resource": {
            "id": "CAP-123",
            "custom_id": "{{customId}}",
            "amount": { "value": "{{value}}", "currency_code": "{{currency}}" }
          }
        }
        """;

    [Fact]
    public void ParsesCompletedCapture_WithUserAndAmount()
    {
        var userId = Guid.NewGuid();

        var evt = _sut.ParseCaptureCompletedEvent(CaptureCompletedBody(userId.ToString(), "25.00", "USD"));

        evt.Should().NotBeNull();
        evt!.CaptureId.Should().Be("CAP-123");
        evt.UserId.Should().Be(userId);
        evt.Amount.Should().Be(25.00m);
        evt.Currency.Should().Be("USD");
    }

    [Fact]
    public void ReturnsNull_ForNonCaptureEvent()
    {
        var body = """
        { "event_type": "CHECKOUT.ORDER.APPROVED", "resource": { "id": "ORD-1" } }
        """;

        _sut.ParseCaptureCompletedEvent(body).Should().BeNull();
    }

    [Theory]
    [InlineData("")]            // missing
    [InlineData("not-a-guid")]  // unparseable
    [InlineData("00000000-0000-0000-0000-000000000000")] // empty guid
    public void ReturnsNull_WhenCustomIdIsNotAValidUser(string customId)
    {
        _sut.ParseCaptureCompletedEvent(CaptureCompletedBody(customId)).Should().BeNull();
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-5.00")]
    public void ReturnsNull_ForNonPositiveAmount(string value)
    {
        _sut.ParseCaptureCompletedEvent(CaptureCompletedBody(Guid.NewGuid().ToString(), value)).Should().BeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{ not json")]
    public void ReturnsNull_ForEmptyOrMalformedBody(string body)
    {
        _sut.ParseCaptureCompletedEvent(body).Should().BeNull();
    }
}
