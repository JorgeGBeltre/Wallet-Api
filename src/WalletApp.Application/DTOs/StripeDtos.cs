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
        public string? FailureReason { get; set; } // Populated for failed payments (Action == Fail)
        public StripeLedgerAction Action { get; set; }
    }

    public enum StripeLedgerAction
    {
        Credit,
        Debit,
        Fail
    }

    /// <summary>
    /// Thrown when a Stripe webhook payload cannot be verified against the signing secret
    /// (or fails to parse). The controller maps this to a 4xx so the failure surfaces in the
    /// Stripe dashboard, while genuinely-unhandled-but-verified events still ack with 2xx.
    /// </summary>
    public sealed class StripeSignatureVerificationException : Exception
    {
        public StripeSignatureVerificationException(string message, Exception? inner = null)
            : base(message, inner) { }
    }
}
