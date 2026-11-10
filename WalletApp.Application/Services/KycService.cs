using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Services;

public class KycService : IKycService
{
    private readonly IUserRepository _userRepository;
    private readonly IAuditLogRepository _auditLogRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IKycProviderClient _kycProviderClient;

    public static readonly Error NotConfiguredError =
        new("Kyc.NotConfigured", "Identity verification is not available yet.");

    public KycService(
        IUserRepository userRepository,
        IAuditLogRepository auditLogRepository,
        IUnitOfWork unitOfWork,
        IKycProviderClient kycProviderClient)
    {
        _userRepository = userRepository;
        _auditLogRepository = auditLogRepository;
        _unitOfWork = unitOfWork;
        _kycProviderClient = kycProviderClient;
    }

    public async Task<Result<KycTokenResponse>> GenerateSdkTokenAsync(Guid userId)
    {
        var user = await _userRepository.GetByIdAsync(userId)
            ?? throw new KeyNotFoundException("User not found.");

        if (!_kycProviderClient.IsConfigured)
        {
            // Honest failure: no real KYC provider (Sumsub/Veriff) credentials are present yet.
            // Never fabricate a token — the client must handle this as "verification unavailable".
            return Result.Failure<KycTokenResponse>(NotConfiguredError);
        }

        return await CallProviderForSdkTokenAsync(user.Id);
    }

    /// <summary>
    /// Delegates to the real provider client (Sumsub today) once configured. Kept as a seam so
    /// tests can assert the service never calls out when unconfigured.
    /// </summary>
    private Task<Result<KycTokenResponse>> CallProviderForSdkTokenAsync(Guid userId)
    {
        return _kycProviderClient.GetSdkTokenAsync(userId);
    }

    public async Task<KycStatusResponse> SubmitKycAsync(Guid userId, KycSubmitRequest request)
    {
        var user = await _userRepository.GetByIdAsync(userId)
            ?? throw new KeyNotFoundException("User not found.");

        if (string.Equals(user.KycStatus, "APPROVED", StringComparison.OrdinalIgnoreCase))
        {
            return new KycStatusResponse("APPROVED", null, user.UpdatedAt);
        }

        user.KycStatus = "PENDING";
        user.UpdatedAt = DateTime.UtcNow;
        _userRepository.Update(user);

        await _auditLogRepository.AddAsync(new AuditLog
        {
            UserId = user.Id,
            Action = "KYC_SUBMITTED",
            IpAddress = "Client",
            Metadata = $"Manual KYC verification requested (type: {request.DocumentType.Trim()}).",
            Severity = "INFO",
            CreatedAt = DateTime.UtcNow
        });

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
        // Signature is verified upstream (controller) with the provider secret.
        if (!Guid.TryParse(payload.UserId, out Guid userId))
            throw new ArgumentException("Invalid User ID in KYC webhook.");

        var user = await _userRepository.GetByIdAsync(userId)
            ?? throw new KeyNotFoundException("User not found.");

        var newStatus = payload.Status?.ToLowerInvariant() switch
        {
            "approved" => "APPROVED",
            "rejected" => "REJECTED",
            _ => null
        };

        // Unknown status or no change → idempotent no-op, so a redelivered webhook does not
        // write a duplicate audit log or re-touch the user.
        if (newStatus is null ||
            string.Equals(user.KycStatus, newStatus, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        user.KycStatus = newStatus;
        user.UpdatedAt = DateTime.UtcNow;

        await _auditLogRepository.AddAsync(new AuditLog
        {
            UserId = user.Id,
            Action = newStatus == "APPROVED" ? "KYC_APPROVED" : "KYC_REJECTED",
            IpAddress = "Webhook",
            Metadata = newStatus == "APPROVED"
                ? "KYC verified via provider webhook."
                : $"KYC rejected. Reason: {payload.Reason}",
            CreatedAt = DateTime.UtcNow
        });

        _userRepository.Update(user);
        await _unitOfWork.SaveChangesAsync();
    }
}
