using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using WalletApp.Domain.Entities;

namespace WalletApp.Domain.Interfaces;

public interface IPaymentTransactionRepository : IRepository<PaymentTransaction>
{
    Task<PaymentTransaction?> GetByReferenceAsync(string transactionReference);
    Task<PaymentTransaction?> GetByIdempotencyKeyAsync(string idempotencyKey);
    Task<IEnumerable<PaymentTransaction>> GetByUserIdAsync(Guid userId);
}
