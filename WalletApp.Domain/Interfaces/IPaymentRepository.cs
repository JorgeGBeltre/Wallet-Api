using System.Threading.Tasks;
using WalletApp.Domain.Entities;

namespace WalletApp.Domain.Interfaces
{
    public interface IPaymentRepository : IRepository<Payment>
    {
        /// <summary>Returns the payment for a provider order id, or null if none exists.</summary>
        Task<Payment?> GetByOrderIdAsync(string orderId);
    }
}
