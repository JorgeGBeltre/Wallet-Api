using System;
using System.Threading.Tasks;
using WalletApp.Domain.Entities;

namespace WalletApp.Domain.Interfaces
{
    public interface ISignupSessionRepository : IRepository<SignupSession>
    {
        Task<SignupSession?> GetByTokenAsync(string token);
        Task<SignupSession?> GetActiveByUserIdAsync(Guid userId);
    }
}
