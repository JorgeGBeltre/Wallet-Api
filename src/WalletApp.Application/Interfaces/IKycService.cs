using WalletApp.Application.DTOs;

namespace WalletApp.Application.Interfaces;

public interface IKycService
{
    Task<KycTokenResponse> GenerateSdkTokenAsync(Guid userId);
    Task<KycStatusResponse> SubmitKycAsync(Guid userId, KycSubmitRequest request);
    Task<KycStatusResponse?> GetKycStatusAsync(Guid userId);
    Task ProcessWebhookAsync(KycWebhookPayload payload);
}
