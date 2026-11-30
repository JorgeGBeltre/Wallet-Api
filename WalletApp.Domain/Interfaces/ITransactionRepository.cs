using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using WalletApp.Domain.Entities;

namespace WalletApp.Domain.Interfaces
{
    public interface ITransactionRepository : IRepository<Transaction>
    {
        Task<IEnumerable<Transaction>> GetByWalletIdAsync(Guid walletId);
        Task<IEnumerable<Transaction>> GetPendingTransactionsAsync();
    }

    public interface IPagedTransactionRepository
    {
        Task<(IReadOnlyList<Transaction> Items, int TotalCount)> GetPagedHistoryAsync(
            IReadOnlyCollection<Guid> walletIds,
            IReadOnlyCollection<string> addresses,
            int page,
            int pageSize);
    }
}
