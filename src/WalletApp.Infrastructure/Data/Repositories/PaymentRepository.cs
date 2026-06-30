using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;

namespace WalletApp.Infrastructure.Data.Repositories
{
    public class PaymentRepository : Repository<Payment>, IPaymentRepository
    {
        public PaymentRepository(ApplicationDbContext context) : base(context)
        {
        }

        public async Task<Payment?> GetByOrderIdAsync(string orderId)
        {
            return await _context.Set<Payment>().FirstOrDefaultAsync(p => p.OrderId == orderId);
        }
    }
}
