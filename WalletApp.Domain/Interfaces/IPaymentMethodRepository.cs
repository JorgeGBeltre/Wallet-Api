using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using WalletApp.Domain.Entities;

namespace WalletApp.Domain.Interfaces;

public interface IPaymentMethodRepository : IRepository<PaymentMethod>
{
    Task<IEnumerable<PaymentMethod>> GetByUserIdAsync(Guid userId);
    Task<PaymentMethod?> GetDefaultAsync(Guid userId);
    Task<PaymentMethod?> GetByTokenAsync(string paymentToken);
    Task ClearDefaultAsync(Guid userId);
}
