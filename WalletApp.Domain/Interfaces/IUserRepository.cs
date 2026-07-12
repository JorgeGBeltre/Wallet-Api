using System.Threading.Tasks;
using WalletApp.Domain.Entities;

namespace WalletApp.Domain.Interfaces
{
    public interface IUserRepository : IRepository<User>
    {
        Task<User?> GetByEmailAsync(string email);
        Task<User?> GetByGoogleIdAsync(string googleId);
    }
}
