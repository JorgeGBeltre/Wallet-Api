using System;
using WalletApp.Domain.Primitives;

namespace WalletApp.Domain.Entities
{
    /// <summary>
    /// Append-only fiat/cash ledger entry. The user's balance for a currency is the
    /// sum of its entries (positive = credit, negative = debit). <see cref="Reference"/>
    /// is an external id (e.g. a PayPal capture id) and is unique, giving idempotent credits.
    /// </summary>
    public class LedgerEntry : AuditableEntity
    {
        public LedgerEntry() : base(Guid.NewGuid()) { }

        public Guid UserId { get; set; }
        public string Currency { get; set; } = "USD";
        public decimal Amount { get; set; }
        public string EntryType { get; set; } = string.Empty; // e.g. PAYPAL_TOPUP
        public string Reference { get; set; } = string.Empty; // external id (idempotency key)
        public string? Description { get; set; }
    }
}
