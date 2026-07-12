using System.Threading.Tasks;
using WalletApp.Domain.Entities;

namespace WalletApp.Domain.Interfaces
{
    public interface IUserSessionRepository : IRepository<UserSession>
    {
        Task<UserSession?> GetActiveByTokenHashAsync(string tokenHash);
    }
}
