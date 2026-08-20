using System;
using System.Text.Json.Serialization;

namespace WalletApp.Application.DTOs
{
    public class SwappedGetWidgetUrlRequest
    {
        public string? CurrencyCode { get; set; } // e.g. "ETH", "BTC", "SOL", "USDC"
        public string? WalletAddress { get; set; } // destination address or multi-address string
        public string? BaseCurrencyCode { get; set; } // e.g. "USD", "EUR"
        public decimal? BaseCurrencyAmount { get; set; }
        public decimal? QuoteCurrencyAmount { get; set; }
        public string? BaseCountry { get; set; } // ISO 2-letter country code
        public string? Method { get; set; } // payment group e.g. "creditcard"
        public string? RedirectUrl { get; set; }
        public decimal? Markup { get; set; } // 0 to 5
    }

    public class SwappedGetOfframpWidgetUrlRequest
    {
        public string? CryptoCurrencyCode { get; set; } // e.g. "ETH", "BTC"
        public string? FiatCurrencyCode { get; set; } // e.g. "USD", "EUR"
        public decimal? CryptoCurrencyAmount { get; set; }
        public decimal? FiatCurrencyAmount { get; set; }
        public string? BaseCountry { get; set; }
        public string? Method { get; set; }
        public bool? UserSendsFunds { get; set; } = true;
    }

    public class SwappedWidgetUrlResponse
    {
        public string Url { get; set; } = string.Empty;
        public string Signature { get; set; } = string.Empty;
        public string ApiKey { get; set; } = string.Empty;
    }

    public class SwappedPricingRequest
    {
        [JsonPropertyName("payment_method")]
        public string PaymentMethod { get; set; } = "creditcard";

        [JsonPropertyName("fiat_currency")]
        public string FiatCurrency { get; set; } = "USD";

        [JsonPropertyName("fiat_amount")]
        public decimal? FiatAmount { get; set; }

        [JsonPropertyName("crypto_currency")]
        public string CryptoCurrency { get; set; } = "ETH";

        [JsonPropertyName("crypto_amount")]
        public decimal? CryptoAmount { get; set; }

        [JsonPropertyName("region")]
        public string Region { get; set; } = "US";

        [JsonPropertyName("markup")]
        public decimal? Markup { get; set; }
    }

    public class SwappedPricingData
    {
        [JsonPropertyName("crypto_amount")]
        public decimal? CryptoAmount { get; set; }

        [JsonPropertyName("crypto_currency")]
        public string? CryptoCurrency { get; set; }

        [JsonPropertyName("crypto_unit_price")]
        public decimal? CryptoUnitPrice { get; set; }

        [JsonPropertyName("network_fee")]
        public decimal? NetworkFee { get; set; }

        [JsonPropertyName("network_fee_local")]
        public decimal? NetworkFeeLocal { get; set; }

        [JsonPropertyName("fiat_amount_incl_fees")]
        public decimal? FiatAmountInclFees { get; set; }

        [JsonPropertyName("fiat_amount_excl_fees")]
        public decimal? FiatAmountExclFees { get; set; }

        [JsonPropertyName("fiat_amount_incl_fees_local")]
        public decimal? FiatAmountInclFeesLocal { get; set; }

        [JsonPropertyName("fiat_amount_excl_fees_local")]
        public decimal? FiatAmountExclFeesLocal { get; set; }

        [JsonPropertyName("fiat_currency")]
        public string? FiatCurrency { get; set; }

        [JsonPropertyName("markup_fiat_value")]
        public decimal? MarkupFiatValue { get; set; }

        [JsonPropertyName("processing_fee")]
        public decimal? ProcessingFee { get; set; }

        [JsonPropertyName("payment_method")]
        public string? PaymentMethod { get; set; }

        [JsonPropertyName("payment_group")]
        public string? PaymentGroup { get; set; }
    }

    public class SwappedPricingResponse
    {
        [JsonPropertyName("success")]
        public bool Success { get; set; }

        [JsonPropertyName("data")]
        public SwappedPricingData? Data { get; set; }
    }

    public class SwappedOrderStatusRequest
    {
        [JsonPropertyName("order_id")]
        public string OrderId { get; set; } = string.Empty;
    }

    public class SwappedOrderStatusData
    {
        [JsonPropertyName("order_id")]
        public string? OrderId { get; set; }

        [JsonPropertyName("external_customer_id")]
        public string? ExternalCustomerId { get; set; }

        [JsonPropertyName("order_status")]
        public string? OrderStatus { get; set; }

        [JsonPropertyName("order_type")]
        public string? OrderType { get; set; }

        [JsonPropertyName("order_crypto")]
        public string? OrderCrypto { get; set; }

        [JsonPropertyName("order_crypto_amount")]
        public object? OrderCryptoAmount { get; set; }

        [JsonPropertyName("order_crypto_address")]
        public string? OrderCryptoAddress { get; set; }

        [JsonPropertyName("order_crypto_tag")]
        public object? OrderCryptoTag { get; set; }

        [JsonPropertyName("order_amount_usd")]
        public object? OrderAmountUsd { get; set; }

        [JsonPropertyName("order_amount_usd_plus_fees")]
        public object? OrderAmountUsdPlusFees { get; set; }

        [JsonPropertyName("order_amount_eur")]
        public object? OrderAmountEur { get; set; }

        [JsonPropertyName("order_amount_eur_plus_fees")]
        public object? OrderAmountEurPlusFees { get; set; }

        [JsonPropertyName("network")]
        public string? Network { get; set; }

        [JsonPropertyName("transaction_id")]
        public string? TransactionId { get; set; }

        [JsonPropertyName("markup_fiat_value")]
        public object? MarkupFiatValue { get; set; }

        [JsonPropertyName("processing_fee")]
        public object? ProcessingFee { get; set; }
    }

    public class SwappedOrderStatusResponse
    {
        [JsonPropertyName("success")]
        public bool Success { get; set; }

        [JsonPropertyName("data")]
        public SwappedOrderStatusData? Data { get; set; }
    }

    public enum SwappedLedgerAction
    {
        None,
        Credit,
        Debit,
        Fail
    }

    public class SwappedWebhookEventResponse
    {
        public string EventType { get; set; } = string.Empty;
        public Guid UserId { get; set; }
        public decimal Amount { get; set; }
        public string Currency { get; set; } = "USD";
        public string OrderId { get; set; } = string.Empty;
        public string Reference { get; set; } = string.Empty;
        public string? FailureReason { get; set; }
        public SwappedLedgerAction Action { get; set; }
    }
}
