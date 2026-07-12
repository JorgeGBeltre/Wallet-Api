using WalletApp.Infrastructure.External.PayPal;

namespace WalletApp.UnitTests.Payments;

public sealed class PayPalCurrencyTests
{
    [Theory]
    [InlineData(25, "USD", "25.00")]
    [InlineData(25.5, "EUR", "25.50")]
    [InlineData(9.999, "USD", "10.00")]   // rounds to 2 decimals
    public void FormatsTwoDecimalCurrencies(decimal amount, string currency, string expected)
    {
        PayPalCurrency.Format(amount, currency).Should().Be(expected);
    }

    [Theory]
    [InlineData(1000, "JPY", "1000")]
    [InlineData(1500.4, "HUF", "1500")]   // no decimal point for whole-number currencies
    [InlineData(2000, "TWD", "2000")]
    public void FormatsZeroDecimalCurrencies(decimal amount, string currency, string expected)
    {
        PayPalCurrency.Format(amount, currency).Should().Be(expected);
    }
}
