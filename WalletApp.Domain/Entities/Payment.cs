using System;
using WalletApp.Domain.Primitives;

namespace WalletApp.Domain.Entities
{
    /// <summary>
    /// Reconciliation record of an external payment (e.g. a PayPal top-up order) and its
    /// lifecycle. Distinct from <see cref="LedgerEntry"/>, which only records settled money
    /// movements: a Payment also tracks created-but-not-captured and failed attempts, so it can
    /// be reconciled against the provider's dashboard.
    /// </summary>
    public class Payment : AuditableEntity
    {
        public Payment() : base(Guid.NewGuid()) { }

        public Guid UserId { get; set; }
        public string Provider { get; set; } = "PayPal";
        public string OrderId { get; set; } = string.Empty;   // provider order id (unique)
        public string? CaptureId { get; set; }                // provider capture id, once captured
        public decimal Amount { get; set; }
        public string Currency { get; set; } = "USD";
        public string Status { get; set; } = PaymentStatus.Created;
        public string? FailureReason { get; set; }            // provider issue code on failure
    }

    /// <summary>Well-known <see cref="Payment.Status"/> values.</summary>
    public static class PaymentStatus
    {
        public const string Created = "CREATED";
        public const string Completed = "COMPLETED";
        public const string Failed = "FAILED";
    }
}
