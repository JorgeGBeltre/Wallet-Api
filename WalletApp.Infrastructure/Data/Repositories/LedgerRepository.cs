using System;
using System.Buffers.Binary;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;

namespace WalletApp.Infrastructure.Data.Repositories
{
    public class LedgerRepository : Repository<LedgerEntry>, ILedgerRepository, ILedgerLockRepository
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
            var normalized = (currency ?? string.Empty).Trim().ToUpperInvariant();
            return await _context.Set<LedgerEntry>()
                .Where(e => e.UserId == userId && e.Currency.ToUpper() == normalized)
                .SumAsync(e => (decimal?)e.Amount) ?? 0m;
        }

        public async Task<bool> ExecuteWithAccountLockAsync(Guid userId, string currency, Func<Task<bool>> action)
        {
            if (!_context.Database.IsRelational() || _context.Database.CurrentTransaction is not null)
            {
                return await action();
            }

            var lockKey = ComputeAdvisoryLockKey(userId, currency);
            var strategy = _context.Database.CreateExecutionStrategy();

            return await strategy.ExecuteAsync(async () =>
            {
                await using var tx = await _context.Database.BeginTransactionAsync();
                if (_context.Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true)
                {
                    await _context.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock({0});", lockKey);
                }

                var succeeded = await action();
                if (succeeded)
                {
                    await tx.CommitAsync();
                }
                else
                {
                    await tx.RollbackAsync();
                }

                return succeeded;
            });
        }

        private static long ComputeAdvisoryLockKey(Guid userId, string currency)
        {
            var bytes = Encoding.UTF8.GetBytes($"ledger:{userId:N}:{currency.Trim().ToUpperInvariant()}");
            Span<byte> hash = stackalloc byte[32];
            SHA256.HashData(bytes, hash);
            return BinaryPrimitives.ReadInt64BigEndian(hash[..8]);
        }
    }
}
