using System;

namespace WalletApp.Application.DTOs
{
    public class StripeCreatePaymentIntentRequest
    {
        public decimal Amount { get; set; }
        public string Currency { get; set; } = "USD";
        public string Description { get; set; } = string.Empty;
    }

    public class StripePaymentIntentResponse
    {
        public string PaymentIntentId { get; set; } = string.Empty;
        public string ClientSecret { get; set; } = string.Empty;
    }

    public class StripeWebhookEventResponse
    {
        public string EventType { get; set; } = string.Empty;
        public Guid UserId { get; set; }
        public decimal Amount { get; set; }
        public string Currency { get; set; } = "USD";
        public string SessionId { get; set; } = string.Empty; // Kept empty or mapped to PaymentIntentId
        public string PaymentIntentId { get; set; } = string.Empty;
        public string Reference { get; set; } = string.Empty; // Transaction or refund ID
        public StripeLedgerAction Action { get; set; }
    }

    public enum StripeLedgerAction
    {
        Credit,
        Debit
    }
}
