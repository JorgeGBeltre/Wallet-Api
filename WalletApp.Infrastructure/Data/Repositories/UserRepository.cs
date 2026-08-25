using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;

namespace WalletApp.Infrastructure.Data.Repositories
{
    public class UserRepository : Repository<User>, IUserRepository
    {
        public UserRepository(ApplicationDbContext context) : base(context)
        {
        }

        public async Task<User?> GetByEmailAsync(string email)
        {
            var lowerEmail = email.ToLowerInvariant();
            return await _context.Users
                .Include(u => u.Wallets)
                .FirstOrDefaultAsync(u => u.Email.ToLower() == lowerEmail);
        }

        public async Task<User?> GetByPhoneAsync(string phone)
        {
            var trimmedPhone = phone.Trim();
            return await _context.Users
                .Include(u => u.Wallets)
                .FirstOrDefaultAsync(u => u.Phone == trimmedPhone);
        }

        public async Task<User?> GetByGoogleIdAsync(string googleId)
        {
            return await _context.Users
                .Include(u => u.Wallets)
                .FirstOrDefaultAsync(u => u.GoogleId == googleId);
        }

        public async Task<User?> GetByGoogleSubjectAsync(string googleSubject)
        {
            return await _context.Users
                .Include(u => u.Wallets)
                .FirstOrDefaultAsync(u => u.GoogleSubject == googleSubject);
        }
    }
}
