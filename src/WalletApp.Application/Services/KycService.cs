using Microsoft.Extensions.Configuration;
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
    private readonly IConfiguration _configuration;

    public static readonly Error NotConfiguredError =
        new("Kyc.NotConfigured", "Identity verification is not available yet.");

    public KycService(
        IUserRepository userRepository,
        IAuditLogRepository auditLogRepository,
        IUnitOfWork unitOfWork,
        IConfiguration configuration)
    {
        _userRepository = userRepository;
        _auditLogRepository = auditLogRepository;
        _unitOfWork = unitOfWork;
        _configuration = configuration;
    }

    public async Task<Result<KycTokenResponse>> GenerateSdkTokenAsync(Guid userId)
    {
        var user = await _userRepository.GetByIdAsync(userId)
            ?? throw new KeyNotFoundException("User not found.");

        if (!IsProviderConfigured())
        {
            // Honest failure: no real KYC provider (Sumsub/Veriff) credentials are present yet.
            // Never fabricate a token — the client must handle this as "verification unavailable".
            return Result.Failure<KycTokenResponse>(NotConfiguredError);
        }

        return await CallProviderForSdkTokenAsync(user.Id);
    }

    /// <summary>
    /// A real provider is considered configured once its API token/secret is supplied via
    /// configuration (e.g. "Kyc:Provider" + "Kyc:ApiToken"). Both are absent today.
    /// </summary>
    private bool IsProviderConfigured()
    {
        var provider = _configuration["Kyc:Provider"];
        var apiToken = _configuration["Kyc:ApiToken"];
        return !string.IsNullOrWhiteSpace(provider) && !string.IsNullOrWhiteSpace(apiToken);
    }

    // TODO(kyc-provider): Once Kyc:Provider / Kyc:ApiToken / Kyc:BaseUrl credentials are supplied,
    // implement the real Sumsub/Veriff HTTP call here to mint a short-lived SDK token for `userId`
    // (e.g. POST {BaseUrl}/resources/sdkIntegrations/levels/{levelName}/websdkLink with the
    // provider's HMAC-signed auth headers) and return Result.Success(new KycTokenResponse { ... }).
    private Task<Result<KycTokenResponse>> CallProviderForSdkTokenAsync(Guid userId)
    {
        throw new NotImplementedException(
            "Real KYC provider integration is not implemented yet. " +
            "IsProviderConfigured() must stay false until Kyc:Provider/Kyc:ApiToken are set.");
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
