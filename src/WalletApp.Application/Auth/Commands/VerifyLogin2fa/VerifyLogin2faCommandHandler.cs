using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.VerifyLogin2fa;

internal sealed class VerifyLogin2faCommandHandler : IRequestHandler<VerifyLogin2faCommand, Result<AuthResponse>>
{
    private readonly IUserRepository _userRepository;
    private readonly IUserSessionRepository _sessionRepository;
    private readonly IArgon2Service _argon2Service;
    private readonly ITokenService _tokenService;
    private readonly ITotpService _totpService;
    private readonly IUnitOfWork _unitOfWork;

    public VerifyLogin2faCommandHandler(
        IUserRepository userRepository,
        IUserSessionRepository sessionRepository,
        IArgon2Service argon2Service,
        ITokenService tokenService,
        ITotpService totpService,
        IUnitOfWork unitOfWork)
    {
        _userRepository = userRepository;
        _sessionRepository = sessionRepository;
        _argon2Service = argon2Service;
        _tokenService = tokenService;
        _totpService = totpService;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result<AuthResponse>> Handle(VerifyLogin2faCommand request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByEmailAsync(request.Email);
        if (user is null)
            return new Error("Auth.InvalidCredentials", "Invalid email or password.");

        // Security: always re-verify the password here. Never issue tokens on the strength of a
        // TOTP code alone — an attacker who only has the code (but not the password) must not pass.
        bool isPasswordCorrect = _argon2Service.VerifyPassword(request.Password, user.PasswordHash, user.PasswordSalt);
        if (!isPasswordCorrect)
            return new Error("Auth.InvalidCredentials", "Invalid email or password.");

        if (string.IsNullOrEmpty(user.TotpSecret) || !user.TotpEnabled)
            return new Error("TwoFactor.NotEnabled", "Two-factor authentication is not enabled for this account.");

        if (!_totpService.VerifyCode(user.TotpSecret, request.Code))
            return new Error("TwoFactor.InvalidCode", "Invalid or expired authentication code.");

        user.FailedLoginAttempts = 0;
        user.IsLocked = false;
        user.LockedUntil = null;
        user.LastLoginAt = DateTime.UtcNow;
        _userRepository.Update(user);

        var accessToken = _tokenService.GenerateAccessToken(user);
        var refreshToken = _tokenService.GenerateRefreshToken();
        var refreshHash = BCrypt.Net.BCrypt.HashPassword(refreshToken);

        var session = new UserSession
        {
            UserId = user.Id,
            RefreshTokenHash = refreshHash,
            ExpiresAt = DateTime.UtcNow.AddDays(7)
        };

        await _sessionRepository.AddAsync(session);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new AuthResponse(true, accessToken, refreshToken, user.Email, user.FullName, null, user.Id, user.KycStatus);
    }
}
