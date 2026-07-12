using System.Threading.Tasks;

namespace WalletApp.Application.Interfaces
{
    public record MonCashPaymentResult(bool Success, string? Token, string? RedirectUrl, string? ErrorMessage);
    public record MonCashCaptureResult(string Status, decimal Amount, string TransactionId);

    public interface IMonCashClient
    {
        Task<MonCashPaymentResult> CreatePaymentAsync(string orderId, decimal amount);
        Task<MonCashCaptureResult> RetrieveTransactionAsync(string transactionId);
    }
}
