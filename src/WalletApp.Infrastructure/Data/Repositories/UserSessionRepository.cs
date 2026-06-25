using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;

namespace WalletApp.Infrastructure.Data.Repositories
{
    public class UserSessionRepository : Repository<UserSession>, IUserSessionRepository
    {
        public UserSessionRepository(ApplicationDbContext context) : base(context)
        {
        }

        public async Task<UserSession?> GetActiveByTokenHashAsync(string tokenHash)
        {
            return await _context.UserSessions
                .Include(s => s.User)
                .FirstOrDefaultAsync(s => s.RefreshTokenHash == tokenHash && s.IsActive && s.ExpiresAt > DateTime.UtcNow);
        }
    }
}
