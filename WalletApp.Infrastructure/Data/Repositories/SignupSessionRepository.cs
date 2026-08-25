using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;

namespace WalletApp.Infrastructure.Data.Repositories
{
    public class SignupSessionRepository : Repository<SignupSession>, ISignupSessionRepository
    {
        public SignupSessionRepository(ApplicationDbContext context) : base(context)
        {
        }

        public async Task<SignupSession?> GetByTokenAsync(string token)
        {
            if (string.IsNullOrWhiteSpace(token))
                return null;

            return await _context.Set<SignupSession>()
                .Include(s => s.User)
                .Where(s => s.SessionToken == token && s.ExpiresAt > DateTime.UtcNow && !s.IsCompleted)
                .OrderByDescending(s => s.CreatedAt)
                .FirstOrDefaultAsync();
        }

        public async Task<SignupSession?> GetActiveByUserIdAsync(Guid userId)
        {
            return await _context.Set<SignupSession>()
                .Include(s => s.User)
                .Where(s => s.UserId == userId && s.ExpiresAt > DateTime.UtcNow && !s.IsCompleted)
                .OrderByDescending(s => s.CreatedAt)
                .FirstOrDefaultAsync();
        }
    }
}
