using System;
using System.Collections.Generic;
using System.Globalization;

namespace WalletApp.Infrastructure.External.PayPal
{
    /// <summary>
    /// Formats monetary amounts the way the PayPal Orders v2 API expects: the <c>value</c> string
    /// must carry the exact number of decimals the currency supports. Most are 2-decimal, but a
    /// few currencies are whole-number only and PayPal rejects a decimal point for them.
    /// </summary>
    public static class PayPalCurrency
    {
        // Currencies PayPal supports only as whole numbers (no decimals).
        // https://developer.paypal.com/api/rest/reference/currency-codes/
        private static readonly HashSet<string> ZeroDecimal = new(StringComparer.OrdinalIgnoreCase)
        {
            "HUF", "JPY", "TWD"
        };

        public static string Format(decimal amount, string currency)
        {
            var decimals = ZeroDecimal.Contains(currency ?? string.Empty) ? 0 : 2;
            return Math.Round(amount, decimals, MidpointRounding.ToEven)
                .ToString("F" + decimals, CultureInfo.InvariantCulture);
        }
    }
}
