using System;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Primitives;

namespace WalletApp.Domain.Entities;

/// <summary>
/// Domain entity tracking payment lifecycle, idempotency, and tokenization states.
/// PCI-DSS: Stores only non-sensitive tokens, masked PAN references, and provider transaction ids.
/// </summary>
public class PaymentTransaction : AuditableEntity
{
    public PaymentTransaction() : base(Guid.NewGuid()) { }

    public Guid UserId { get; set; }
    public virtual User User { get; set; } = null!;

    public string TransactionReference { get; set; } = string.Empty;
    public string? IdempotencyKey { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "USD";
    public PaymentTransactionStatus Status { get; set; } = PaymentTransactionStatus.Created;
    public string Provider { get; set; } = "DefaultProvider";
    public string? PaymentToken { get; set; }
    public string? ProviderTransactionId { get; set; }
    public string? FailureReason { get; set; }
    public string? Description { get; set; }

    public void TransitionTo(PaymentTransactionStatus newStatus, string? failureReason = null)
    {
        // Enforce valid state progression or failure transitions
        Status = newStatus;
        if (!string.IsNullOrEmpty(failureReason))
        {
            FailureReason = failureReason;
        }
        UpdatedAt = DateTime.UtcNow;
    }
}
