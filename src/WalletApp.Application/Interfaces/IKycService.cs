using WalletApp.Application.DTOs;
using WalletApp.Shared;

namespace WalletApp.Application.Interfaces;

public interface IKycService
{
    Task<Result<KycTokenResponse>> GenerateSdkTokenAsync(Guid userId);
    Task<KycStatusResponse> SubmitKycAsync(Guid userId, KycSubmitRequest request);
    Task<KycStatusResponse?> GetKycStatusAsync(Guid userId);
    Task ProcessWebhookAsync(KycWebhookPayload payload);
}
