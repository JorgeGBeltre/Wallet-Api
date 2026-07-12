using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.RefreshToken;

internal sealed class RefreshTokenCommandHandler : IRequestHandler<RefreshTokenCommand, Result<AuthResponse>>
{
    private readonly IUserRepository _userRepository;
    private readonly IUserSessionRepository _sessionRepository;
    private readonly ITokenService _tokenService;
    private readonly IUnitOfWork _unitOfWork;

    public RefreshTokenCommandHandler(
        IUserRepository userRepository,
        IUserSessionRepository sessionRepository,
        ITokenService tokenService,
        IUnitOfWork unitOfWork)
    {
        _userRepository = userRepository;
        _sessionRepository = sessionRepository;
        _tokenService = tokenService;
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

        var sessions = await _sessionRepository.FindAsync(
            s => s.UserId == userId && s.IsActive && s.ExpiresAt > DateTime.UtcNow);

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
            return new Error("Token.RefreshInvalid", "Invalid or expired refresh token.");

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
