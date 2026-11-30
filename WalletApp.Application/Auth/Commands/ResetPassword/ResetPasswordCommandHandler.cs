using MediatR;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.ResetPassword;

internal sealed class ResetPasswordCommandHandler : IRequestHandler<ResetPasswordCommand, Result>
{
    private readonly IUserRepository _userRepository;
    private readonly IUserSessionRepository _sessionRepository;
    private readonly IOtpService _otpService;
    private readonly IArgon2Service _argon2Service;
    private readonly ITokenBlacklist _tokenBlacklist;
    private readonly IAuditLogRepository _auditLogRepository;
    private readonly IUnitOfWork _unitOfWork;

    public ResetPasswordCommandHandler(
        IUserRepository userRepository,
        IUserSessionRepository sessionRepository,
        IOtpService otpService,
        IArgon2Service argon2Service,
        ITokenBlacklist tokenBlacklist,
        IAuditLogRepository auditLogRepository,
        IUnitOfWork unitOfWork)
    {
        _userRepository = userRepository;
        _sessionRepository = sessionRepository;
        _otpService = otpService;
        _argon2Service = argon2Service;
        _tokenBlacklist = tokenBlacklist;
        _auditLogRepository = auditLogRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result> Handle(ResetPasswordCommand request, CancellationToken cancellationToken)
    {
        var normalizedEmail = (request.Email ?? string.Empty).Trim().ToLowerInvariant();
        var user = await _userRepository.GetByEmailAsync(normalizedEmail);
        if (user is null ||
            user.IsDeleted ||
            string.Equals(user.AccountStatus, "DELETED", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(user.AccountStatus, "SUSPENDED", StringComparison.OrdinalIgnoreCase))
        {
            return new Error("Otp.Invalid", "Invalid or expired OTP code.");
        }

        bool isValid = await _otpService.VerifyOtpAsync(user.Id, OtpPurpose.PasswordReset, request.Code);
        if (!isValid)
            return new Error("Otp.Invalid", "Invalid or expired OTP code.");

        var salt = new byte[16];
        System.Security.Cryptography.RandomNumberGenerator.Fill(salt);
        var hash = _argon2Service.HashPassword(request.NewPassword, salt);

        user.PasswordHash = hash;
        user.PasswordSalt = salt;
        if (user.FailedLoginAttempts > 0)
        {
            user.FailedLoginAttempts = 0;
            user.IsLocked = false;
            user.LockedUntil = null;
        }
        user.UpdatedAt = DateTime.UtcNow;

        _userRepository.Update(user);

        // Security requirement: Revoke all active sessions and tokens upon password reset
        var activeSessions = await _sessionRepository.FindAsync(s => s.UserId == user.Id && s.IsActive);
        foreach (var session in activeSessions)
        {
            session.IsActive = false;
            _sessionRepository.Update(session);
        }

        await _tokenBlacklist.RevokeUserTokensAsync(user.Id, TimeSpan.FromDays(1), cancellationToken);

        await _auditLogRepository.AddAsync(new AuditLog
        {
            UserId = user.Id,
            Action = "PASSWORD_RESET_COMPLETED",
            Metadata = "Password reset via OTP completed. All active sessions and tokens revoked.",
            Severity = "INFO",
            CreatedAt = DateTime.UtcNow
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
