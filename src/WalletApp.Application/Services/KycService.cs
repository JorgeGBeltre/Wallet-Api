using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;

namespace WalletApp.Application.Services;

public class KycService : IKycService
{
    private readonly IUserRepository _userRepository;
    private readonly IAuditLogRepository _auditLogRepository;
    private readonly IUnitOfWork _unitOfWork;

    public KycService(
        IUserRepository userRepository,
        IAuditLogRepository auditLogRepository,
        IUnitOfWork unitOfWork)
    {
        _userRepository = userRepository;
        _auditLogRepository = auditLogRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task<KycTokenResponse> GenerateSdkTokenAsync(Guid userId)
    {
        var user = await _userRepository.GetByIdAsync(userId)
            ?? throw new KeyNotFoundException("User not found.");

        // MOCK: In production, call Sumsub/Veriff API to generate an SDK token.
        return new KycTokenResponse
        {
            SdkToken = "simulated_sumsub_sdk_token_" + Guid.NewGuid().ToString("N"),
            Provider = "Sumsub_Mock"
        };
    }

    public async Task<KycStatusResponse> SubmitKycAsync(Guid userId, KycSubmitRequest request)
    {
        var user = await _userRepository.GetByIdAsync(userId)
            ?? throw new KeyNotFoundException("User not found.");

        // MOCK: In production, upload docs to Sumsub/Veriff and get back an applicant ID.
        user.KycStatus = "PENDING";
        user.UpdatedAt = DateTime.UtcNow;
        _userRepository.Update(user);
        await _unitOfWork.SaveChangesAsync();

        return new KycStatusResponse("PENDING", null, null);
    }

    public async Task<KycStatusResponse?> GetKycStatusAsync(Guid userId)
    {
        var user = await _userRepository.GetByIdAsync(userId);
        if (user is null) return null;

        return new KycStatusResponse(user.KycStatus, null, null);
    }

    public async Task ProcessWebhookAsync(KycWebhookPayload payload)
    {
        // MOCK: In production, validate payload.Signature with the provider secret key.
        if (!Guid.TryParse(payload.UserId, out Guid userId))
            throw new ArgumentException("Invalid User ID in KYC webhook.");

        var user = await _userRepository.GetByIdAsync(userId)
            ?? throw new KeyNotFoundException("User not found.");

        if (payload.Status.Equals("approved", StringComparison.OrdinalIgnoreCase))
        {
            user.KycStatus = "APPROVED";
            await _auditLogRepository.AddAsync(new AuditLog
            {
                UserId = user.Id,
                Action = "KYC_APPROVED",
                IpAddress = "Webhook",
                Metadata = "KYC verified via Provider SDK.",
                CreatedAt = DateTime.UtcNow
            });
        }
        else if (payload.Status.Equals("rejected", StringComparison.OrdinalIgnoreCase))
        {
            user.KycStatus = "REJECTED";
            await _auditLogRepository.AddAsync(new AuditLog
            {
                UserId = user.Id,
                Action = "KYC_REJECTED",
                IpAddress = "Webhook",
                Metadata = $"KYC rejected. Reason: {payload.Reason}",
                CreatedAt = DateTime.UtcNow
            });
        }

        _userRepository.Update(user);
        await _unitOfWork.SaveChangesAsync();
    }
}
