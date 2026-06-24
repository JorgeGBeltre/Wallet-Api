using WalletApp.Application.DTOs;

namespace WalletApp.Application.Interfaces;

public interface IRemittanceService
{
    Task<RemittanceRateResponse> GetExchangeRateAsync();
    Task<RemittanceResponse> SendRemittanceAsync(Guid userId, RemittanceRequest request);
    Task<IReadOnlyList<RemittanceHistoryItem>> GetHistoryAsync(Guid userId);
    Task<RemittanceStatusResponse?> GetRemittanceStatusAsync(string reference);
    Task<bool> ProcessMonCashWebhookAsync(string orderId, string transactionId, string status);
    // Kept for backward compatibility
    Task<SendRemittanceResponse> SendRemittanceToHaitiAsync(Guid userId, SendRemittanceRequest request);
}
