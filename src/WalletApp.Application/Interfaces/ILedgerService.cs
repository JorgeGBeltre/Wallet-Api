using System;
using System.Threading.Tasks;

namespace WalletApp.Application.Interfaces
{
    /// <summary>
    /// Manages the user's fiat/cash balance via an append-only ledger.
    /// </summary>
    public interface ILedgerService
    {
        /// <summary>
        /// Credits the user's balance. Idempotent on <paramref name="reference"/> — a repeated
        /// reference (e.g. the same PayPal capture id) credits at most once. Returns true when a
        /// new entry was written, false when it was a duplicate or the amount was non-positive.
        /// </summary>
        Task<bool> CreditAsync(Guid userId, string currency, decimal amount, string entryType, string reference, string? description = null);

        Task<decimal> GetBalanceAsync(Guid userId, string currency);
    }
}
