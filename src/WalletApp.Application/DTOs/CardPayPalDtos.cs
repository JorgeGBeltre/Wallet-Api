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
        public string CardNumber { get; set; } = string.Empty; // 16-digit full number, will be encrypted
        public string Cvv { get; set; } = string.Empty;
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
    }

    /// <summary>
    /// A completed-capture webhook event, parsed from PayPal's <c>PAYMENT.CAPTURE.COMPLETED</c>
    /// payload. <see cref="CaptureId"/> equals the capture id returned by capture-order, so
    /// crediting the ledger with it as the reference is idempotent across both paths.
    /// </summary>
    public class PayPalCaptureEvent
    {
        public string CaptureId { get; set; } = string.Empty;
        public Guid UserId { get; set; }
        public decimal Amount { get; set; }
        public string Currency { get; set; } = "USD";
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
