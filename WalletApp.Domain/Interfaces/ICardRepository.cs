using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using WalletApp.Domain.Entities;

namespace WalletApp.Domain.Interfaces
{
    public interface ICardRepository : IRepository<Card>
    {
        Task<IEnumerable<Card>> GetByUserIdAsync(Guid userId);
        Task<Card?> GetDefaultCardAsync(Guid userId);
        Task ClearDefaultAsync(Guid userId);
    }
}
