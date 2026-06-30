using System;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;

namespace WalletApp.Infrastructure.Data.Repositories
{
    public class LedgerRepository : Repository<LedgerEntry>, ILedgerRepository
    {
        public LedgerRepository(ApplicationDbContext context) : base(context)
        {
        }

        public async Task<bool> ExistsByReferenceAsync(string reference)
        {
            return await _context.Set<LedgerEntry>().AnyAsync(e => e.Reference == reference);
        }

        public async Task<decimal> GetBalanceAsync(Guid userId, string currency)
        {
            return await _context.Set<LedgerEntry>()
                .Where(e => e.UserId == userId && e.Currency == currency)
                .SumAsync(e => (decimal?)e.Amount) ?? 0m;
        }
    }
}
