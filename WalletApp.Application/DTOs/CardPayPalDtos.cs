using System;
using System.Collections.Generic;

namespace WalletApp.Application.DTOs
{
    public record CardDto(
        Guid Id,
        string CardholderName,
        string Last4Digits,
        string MaskedNumber,
        string ExpirationMonth,
        string ExpirationYear,
        string CardType,
        string CardCategory,
        bool IsDefault,
        DateTime CreatedAt);

    public class AddCardRequest
    {
        public string CardholderName { get; set; } = string.Empty;
        public string CardToken { get; set; } = string.Empty; // Token/PaymentMethodId from processor (Stripe/PayPal)
        public string Last4Digits { get; set; } = string.Empty; // Last 4 digits for display purposes
        public string ExpirationMonth { get; set; } = string.Empty; // "MM"
        public string ExpirationYear { get; set; } = string.Empty;  // "YYYY"
        public string CardType { get; set; } = "VISA";  // VISA, MASTERCARD, AMEX
        public string CardCategory { get; set; } = "DEBIT"; // DEBIT, CREDIT
        public string BillingAddress { get; set; } = string.Empty;
    }

    public class CardResponse
    {
        public Guid Id { get; set; }
        public string CardholderName { get; set; } = string.Empty;
        public string Last4Digits { get; set; } = string.Empty;
        public string MaskedNumber { get; set; } = string.Empty; // **** **** **** 1234
        public string ExpirationMonth { get; set; } = string.Empty;
        public string ExpirationYear { get; set; } = string.Empty;
        public string CardType { get; set; } = string.Empty;
        public string CardCategory { get; set; } = string.Empty;
        public bool IsDefault { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    public class SetDefaultCardRequest
    {
        public Guid CardId { get; set; }
    }

    public class PayPalCreateOrderRequest
    {
        public decimal Amount { get; set; }
        public string Currency { get; set; } = "USD";
        public string Description { get; set; } = string.Empty;
        public string ReturnUrl { get; set; } = "https://yourapp.com/paypal/success";
        public string CancelUrl { get; set; } = "https://yourapp.com/paypal/cancel";
    }

    public class PayPalOrderResponse
    {
        public string OrderId { get; set; } = string.Empty;
        public string ApprovalUrl { get; set; } = string.Empty; // URL to redirect user for approval
        public string Status { get; set; } = string.Empty;
    }

    public class PayPalCaptureRequest
    {
        public string OrderId { get; set; } = string.Empty;
    }

    public class PayPalCaptureResponse
    {
        public bool Success { get; set; }
        public string TransactionId { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string Currency { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        /// <summary>PayPal error issue code on failure (e.g. INSTRUMENT_DECLINED, PAYER_ACTION_REQUIRED).</summary>
        public string? Issue { get; set; }
    }

    /// <summary>Whether a parsed PayPal payment event adds to or removes from the user's balance.</summary>
    public enum PayPalLedgerAction
    {
        Credit,
        Debit
    }

    /// <summary>
    /// A money-moving PayPal webhook event mapped to a ledger action. <see cref="Reference"/> is
    /// the resource id (capture id for a completed capture, refund id for a refund/reversal) and
    /// is unique per event, so applying it to the ledger is idempotent. <see cref="Amount"/> is
    /// always positive; <see cref="Action"/> decides the sign.
    /// </summary>
    public class PayPalPaymentEvent
    {
        public PayPalLedgerAction Action { get; set; }
        public string Reference { get; set; } = string.Empty;
        public string? CaptureId { get; set; }
        public Guid UserId { get; set; }
        public decimal Amount { get; set; }
        public string Currency { get; set; } = "USD";
        public string EntryType { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
    }

    /// <summary>
    /// The transmission headers PayPal sends with every webhook, used for asymmetric
    /// (certificate-based) signature verification via verify-webhook-signature.
    /// </summary>
    public record PayPalWebhookHeaders(
        string AuthAlgo,
        string CertUrl,
        string TransmissionId,
        string TransmissionSig,
        string TransmissionTime);
}
