using System;
using System.Threading.Tasks;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;

namespace WalletApp.Application.Services
{
    public class LedgerService : ILedgerService
    {
        private readonly ILedgerRepository _ledgerRepository;

        public LedgerService(ILedgerRepository ledgerRepository)
        {
            _ledgerRepository = ledgerRepository;
        }

        public async Task<bool> CreditAsync(
            Guid userId, string currency, decimal amount, string entryType, string reference, string? description = null)
        {
            if (amount <= 0 || string.IsNullOrWhiteSpace(reference) || string.IsNullOrWhiteSpace(currency))
                return false;

            var normalizedCurrency = currency.Trim().ToUpperInvariant();

            if (_ledgerRepository is ILedgerLockRepository lockedRepo)
            {
                return await lockedRepo.ExecuteWithAccountLockAsync(
                    userId, normalizedCurrency, () => CreditCoreAsync(userId, normalizedCurrency, amount, entryType, reference, description));
            }

            return await CreditCoreAsync(userId, normalizedCurrency, amount, entryType, reference, description);
        }

        private async Task<bool> CreditCoreAsync(
            Guid userId, string currency, decimal amount, string entryType, string reference, string? description)
        {
            // Idempotency: never credit the same external reference twice.
            if (await _ledgerRepository.ExistsByReferenceAsync(reference))
                return false;

            await _ledgerRepository.AddAsync(new LedgerEntry
            {
                UserId = userId,
                Currency = currency,
                Amount = amount,
                EntryType = entryType,
                Reference = reference,
                Description = description
            });
            await _ledgerRepository.SaveChangesAsync();
            return true;
        }

        public async Task<bool> DebitAsync(
            Guid userId, string currency, decimal amount, string entryType, string reference, string? description = null)
        {
            if (amount <= 0 || string.IsNullOrWhiteSpace(reference) || string.IsNullOrWhiteSpace(currency))
                return false;

            var normalizedCurrency = currency.Trim().ToUpperInvariant();

            if (_ledgerRepository is ILedgerLockRepository lockedRepo)
            {
                return await lockedRepo.ExecuteWithAccountLockAsync(
                    userId, normalizedCurrency, () => DebitCoreAsync(userId, normalizedCurrency, amount, entryType, reference, description));
            }

            return await DebitCoreAsync(userId, normalizedCurrency, amount, entryType, reference, description);
        }

        private async Task<bool> DebitCoreAsync(
            Guid userId, string currency, decimal amount, string entryType, string reference, string? description)
        {
            // Idempotency: never apply the same external reference twice (e.g. a refund id).
            if (await _ledgerRepository.ExistsByReferenceAsync(reference))
                return false;

            var currentBalance = await _ledgerRepository.GetBalanceAsync(userId, currency);
            if (currentBalance < amount)
                return false;

            await _ledgerRepository.AddAsync(new LedgerEntry
            {
                UserId = userId,
                Currency = currency,
                Amount = -amount, // negative entry reduces the balance
                EntryType = entryType,
                Reference = reference,
                Description = description
            });
            await _ledgerRepository.SaveChangesAsync();
            return true;
        }

        public Task<decimal> GetBalanceAsync(Guid userId, string currency)
        {
            if (string.IsNullOrWhiteSpace(currency))
                return Task.FromResult(0m);

            return _ledgerRepository.GetBalanceAsync(userId, currency.Trim().ToUpperInvariant());
        }
    }
}
