using System;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.ChangePassword;

internal sealed class ChangePasswordCommandHandler : IRequestHandler<ChangePasswordCommand, Result>
{
    private readonly IUserRepository _userRepository;
    private readonly IUserSessionRepository _sessionRepository;
    private readonly IArgon2Service _argon2Service;
    private readonly ITokenBlacklist _tokenBlacklist;
    private readonly IAuditLogRepository _auditLogRepository;
    private readonly IUnitOfWork _unitOfWork;

    public ChangePasswordCommandHandler(
        IUserRepository userRepository,
        IUserSessionRepository sessionRepository,
        IArgon2Service argon2Service,
        ITokenBlacklist tokenBlacklist,
        IAuditLogRepository auditLogRepository,
        IUnitOfWork unitOfWork)
    {
        _userRepository = userRepository;
        _sessionRepository = sessionRepository;
        _argon2Service = argon2Service;
        _tokenBlacklist = tokenBlacklist;
        _auditLogRepository = auditLogRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result> Handle(ChangePasswordCommand request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByIdAsync(request.UserId);
        if (user is null)
            return new Error("User.NotFound", "User not found.");

        if (string.IsNullOrWhiteSpace(user.PasswordHash) || user.PasswordSalt is not { Length: > 0 })
            return new Error("Auth.ExternalAccount", "This account was created with external authentication (e.g., Google or Phone).");

        bool isValid = _argon2Service.VerifyPassword(request.CurrentPassword, user.PasswordHash, user.PasswordSalt);
        if (!isValid)
            return new Error("Auth.InvalidCurrentPassword", "The current password provided is incorrect.");

        // Hash new password with cryptographically secure random salt
        var salt = new byte[16];
        RandomNumberGenerator.Fill(salt);
        var hash = _argon2Service.HashPassword(request.NewPassword, salt);

        user.PasswordHash = hash;
        user.PasswordSalt = salt;
        user.UpdatedAt = DateTime.UtcNow;
        _userRepository.Update(user);

        // Security requirement: Revoke all active sessions upon password change
        var activeSessions = await _sessionRepository.FindAsync(s => s.UserId == user.Id && s.IsActive);
        foreach (var session in activeSessions)
        {
            session.IsActive = false;
            _sessionRepository.Update(session);
        }

        // Invalidate in-flight access tokens for this user
        await _tokenBlacklist.RevokeUserTokensAsync(user.Id, TimeSpan.FromDays(1), cancellationToken);

        // Record security audit event
        await _auditLogRepository.AddAsync(new AuditLog
        {
            UserId = user.Id,
            Action = "PASSWORD_CHANGED",
            IpAddress = request.IpAddress,
            Metadata = "Password changed successfully. All active sessions and tokens revoked.",
            Severity = "INFO",
            CreatedAt = DateTime.UtcNow
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
