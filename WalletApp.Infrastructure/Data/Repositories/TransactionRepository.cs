using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;

namespace WalletApp.Infrastructure.Data.Repositories
{
    public class TransactionRepository : Repository<Transaction>, ITransactionRepository, IPagedTransactionRepository
    {
        public TransactionRepository(ApplicationDbContext context) : base(context)
        {
        }

        public async Task<IEnumerable<Transaction>> GetByWalletIdAsync(Guid walletId)
        {
            return await _context.Transactions
                .Where(t => t.FromWalletId == walletId)
                .OrderByDescending(t => t.CreatedAt)
                .ToListAsync();
        }

        public async Task<IEnumerable<Transaction>> GetPendingTransactionsAsync()
        {
            return await _context.Transactions
                .Where(t => (t.Status == Domain.Enums.TransactionStatus.Pending || t.Status == Domain.Enums.TransactionStatus.Broadcasting)
                            && t.MonCashReference == null)
                .ToListAsync();
        }

        public async Task<(IReadOnlyList<Transaction> Items, int TotalCount)> GetPagedHistoryAsync(
            IReadOnlyCollection<Guid> walletIds,
            IReadOnlyCollection<string> addresses,
            int page,
            int pageSize)
        {
            var lowerAddresses = addresses.Select(a => a.ToLowerInvariant()).ToList();

            var query = _context.Transactions
                .AsNoTracking()
                .Include(t => t.FromWallet)
                .Where(t => (t.FromWalletId.HasValue && walletIds.Contains(t.FromWalletId.Value))
                            || (t.ToAddress != null && lowerAddresses.Contains(t.ToAddress.ToLower())));

            var totalCount = await query.CountAsync();
            var items = await query
                .OrderByDescending(t => t.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return (items, totalCount);
        }
    }
}
