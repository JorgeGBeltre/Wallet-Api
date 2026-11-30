using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.RefreshToken;

internal sealed class RefreshTokenCommandHandler : IRequestHandler<RefreshTokenCommand, Result<AuthResponse>>
{
    private readonly IUserRepository _userRepository;
    private readonly IUserSessionRepository _sessionRepository;
    private readonly ITokenService _tokenService;
    private readonly ITokenBlacklist _tokenBlacklist;
    private readonly IAuditLogRepository _auditLogRepository;
    private readonly IUnitOfWork _unitOfWork;

    public RefreshTokenCommandHandler(
        IUserRepository userRepository,
        IUserSessionRepository sessionRepository,
        ITokenService tokenService,
        ITokenBlacklist tokenBlacklist,
        IAuditLogRepository auditLogRepository,
        IUnitOfWork unitOfWork)
    {
        _userRepository = userRepository;
        _sessionRepository = sessionRepository;
        _tokenService = tokenService;
        _tokenBlacklist = tokenBlacklist;
        _auditLogRepository = auditLogRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result<AuthResponse>> Handle(RefreshTokenCommand request, CancellationToken cancellationToken)
    {
        var principal = _tokenService.GetPrincipalFromExpiredToken(request.AccessToken);
        if (principal is null)
            return new Error("Token.Invalid", "Invalid access token.");

        var userIdClaim = principal.FindFirst("sub");
        if (userIdClaim is null || !Guid.TryParse(userIdClaim.Value, out var userId))
            return new Error("Token.InvalidSub", "Invalid sub claim in token.");

        var user = await _userRepository.GetByIdAsync(userId);
        if (user is null)
            return new Error("User.NotFound", "User not found.");

        if (user.IsDeleted ||
            string.Equals(user.AccountStatus, "DELETED", StringComparison.OrdinalIgnoreCase) ||
            (!user.IsActive && !string.Equals(user.AccountStatus, "PENDING_VERIFICATION", StringComparison.OrdinalIgnoreCase)))
        {
            return new Error("Auth.AccountInactive", "Account is deactivated.");
        }

        if (user.IsLocked && user.LockedUntil.HasValue && user.LockedUntil.Value > DateTime.UtcNow)
            return new Error("Auth.AccountLocked", $"Account is locked until {user.LockedUntil.Value:u}.");

        var sessions = (await _sessionRepository.FindAsync(
            s => s.UserId == userId && s.IsActive && s.ExpiresAt > DateTime.UtcNow))
            .OrderByDescending(s => s.CreatedAt)
            .Take(10)
            .ToList();

        UserSession? matchingSession = null;
        foreach (var session in sessions)
        {
            if (BCrypt.Net.BCrypt.Verify(request.RefreshToken, session.RefreshTokenHash))
            {
                matchingSession = session;
                break;
            }
        }

        if (matchingSession is null)
        {
            // Security requirement: Refresh token reuse detection (bounded to recent inactive sessions to prevent BCrypt CPU DoS)
            var inactiveSessions = (await _sessionRepository.FindAsync(s => s.UserId == userId && !s.IsActive))
                .OrderByDescending(s => s.CreatedAt)
                .Take(10);
            bool isReused = false;
            foreach (var session in inactiveSessions)
            {
                if (BCrypt.Net.BCrypt.Verify(request.RefreshToken, session.RefreshTokenHash))
                {
                    isReused = true;
                    break;
                }
            }

            if (isReused)
            {
                // Breach detected! Invalidate all remaining active sessions for this user
                var activeSessionsToRevoke = await _sessionRepository.FindAsync(s => s.UserId == userId && s.IsActive);
                foreach (var s in activeSessionsToRevoke)
                {
                    s.IsActive = false;
                    _sessionRepository.Update(s);
                }

                await _tokenBlacklist.RevokeUserTokensAsync(userId, TimeSpan.FromDays(1), cancellationToken);

                await _auditLogRepository.AddAsync(new AuditLog
                {
                    UserId = userId,
                    Action = "REFRESH_TOKEN_REUSE_DETECTED",
                    Severity = "CRITICAL",
                    Metadata = "Refresh token reuse detected. All active sessions and tokens revoked.",
                    CreatedAt = DateTime.UtcNow
                });

                await _unitOfWork.SaveChangesAsync(cancellationToken);

                return new Error("Token.ReuseDetected", "Refresh token reuse detected. All sessions revoked for security.");
            }

            return new Error("Token.RefreshInvalid", "Invalid or expired refresh token.");
        }

        // Rotate refresh token (one-time use)
        matchingSession.IsActive = false;
        _sessionRepository.Update(matchingSession);

        var newAccessToken = _tokenService.GenerateAccessToken(user);
        var newRefreshToken = _tokenService.GenerateRefreshToken();
        var newRefreshHash = BCrypt.Net.BCrypt.HashPassword(newRefreshToken);

        var newSession = new UserSession
        {
            UserId = user.Id,
            RefreshTokenHash = newRefreshHash,
            IpAddress = matchingSession.IpAddress,
            ExpiresAt = DateTime.UtcNow.AddDays(7)
        };

        await _sessionRepository.AddAsync(newSession);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new AuthResponse(true, newAccessToken, newRefreshToken, user.Email, user.FullName, null, user.Id, user.KycStatus);
    }
}
