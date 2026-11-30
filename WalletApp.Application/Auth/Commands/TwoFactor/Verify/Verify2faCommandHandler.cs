using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.TwoFactor.Verify;

internal sealed class Verify2faCommandHandler
    : IRequestHandler<Verify2faCommand, Result<TwoFactorStatusResponse>>
{
    private readonly IUserRepository _userRepository;
    private readonly ITotpService _totpService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IKeyVaultService? _keyVaultService;
    private readonly ICacheService? _cacheService;
    private readonly IAuditLogRepository? _auditLogRepository;

    public Verify2faCommandHandler(
        IUserRepository userRepository,
        ITotpService totpService,
        IUnitOfWork unitOfWork,
        IKeyVaultService? keyVaultService = null,
        ICacheService? cacheService = null,
        IAuditLogRepository? auditLogRepository = null)
    {
        _userRepository = userRepository;
        _totpService = totpService;
        _unitOfWork = unitOfWork;
        _keyVaultService = keyVaultService;
        _cacheService = cacheService;
        _auditLogRepository = auditLogRepository;
    }

    public async Task<Result<TwoFactorStatusResponse>> Handle(
        Verify2faCommand request,
        CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(request.UserId);
        if (user is null)
            return new Error("User.NotFound", "User not found.");

        if (string.IsNullOrEmpty(user.TotpSecret))
            return new Error("TwoFactor.NotInitialized", "Call enable before verifying a code.");

        string cacheKey = $"totp_used:{user.Id}:{request.Code}";
        if (_cacheService is not null && await _cacheService.GetAsync<bool>(cacheKey, cancellationToken))
            return new Error("TwoFactor.CodeAlreadyUsed", "This authentication code has already been used.");

        var plainSecret = await TotpSecretProtector.UnprotectAsync(user.TotpSecret, _keyVaultService);
        if (!_totpService.VerifyCode(plainSecret, request.Code))
        {
            user.FailedLoginAttempts++;
            if (user.FailedLoginAttempts >= 5)
            {
                user.IsLocked = true;
                user.LockedUntil = DateTime.UtcNow.AddMinutes(15);
            }
            _userRepository.Update(user);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return new Error("TwoFactor.InvalidCode", "Invalid or expired authentication code.");
        }

        if (_cacheService is not null)
            await _cacheService.SetAsync(cacheKey, true, TimeSpan.FromMinutes(2), cancellationToken);

        user.FailedLoginAttempts = 0;
        user.TotpEnabled = true;
        user.UpdatedAt = DateTime.UtcNow;
        _userRepository.Update(user);

        if (_auditLogRepository is not null)
        {
            await _auditLogRepository.AddAsync(new AuditLog
            {
                UserId = user.Id,
                Action = "TWO_FACTOR_ENABLED",
                ResourceType = "User",
                ResourceId = user.Id.ToString(),
                Metadata = "TOTP two-factor authentication enabled.",
                Severity = "INFO",
                CreatedAt = DateTime.UtcNow
            });
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new TwoFactorStatusResponse(true);
    }
}
