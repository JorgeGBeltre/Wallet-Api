using System;
using System.Threading.Tasks;
using WalletApp.Domain.Entities;

namespace WalletApp.Domain.Interfaces
{
    public interface ILedgerRepository : IRepository<LedgerEntry>
    {
        /// <summary>True when an entry with this external reference already exists (idempotency).</summary>
        Task<bool> ExistsByReferenceAsync(string reference);

        /// <summary>Current balance for a user + currency (sum of entry amounts).</summary>
        Task<decimal> GetBalanceAsync(Guid userId, string currency);
    }
}
