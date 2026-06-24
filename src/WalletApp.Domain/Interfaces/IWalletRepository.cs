using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using WalletApp.Domain.Entities;

namespace WalletApp.Domain.Interfaces
{
    public interface IWalletRepository : IRepository<Wallet>
    {
        Task<IEnumerable<Wallet>> GetByUserIdAsync(Guid userId);
        Task<Wallet?> GetPrimaryWalletAsync(Guid userId, string network);
    }
}
