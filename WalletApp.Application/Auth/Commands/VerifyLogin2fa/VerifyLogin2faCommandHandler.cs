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
    private readonly ICacheService _cacheService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IGoogleTokenValidator? _googleTokenValidator;
    private readonly IKeyVaultService? _keyVaultService;

    public VerifyLogin2faCommandHandler(
        IUserRepository userRepository,
        IUserSessionRepository sessionRepository,
        IArgon2Service argon2Service,
        ITokenService tokenService,
        ITotpService totpService,
        ICacheService cacheService,
        IUnitOfWork unitOfWork,
        IGoogleTokenValidator? googleTokenValidator = null,
        IKeyVaultService? keyVaultService = null)
    {
        _userRepository = userRepository;
        _sessionRepository = sessionRepository;
        _argon2Service = argon2Service;
        _tokenService = tokenService;
        _totpService = totpService;
        _cacheService = cacheService;
        _unitOfWork = unitOfWork;
        _googleTokenValidator = googleTokenValidator;
        _keyVaultService = keyVaultService;
    }

    public async Task<Result<AuthResponse>> Handle(VerifyLogin2faCommand request, CancellationToken cancellationToken)
    {
        var normalizedEmail = (request.Email ?? string.Empty).Trim().ToLowerInvariant();
        var user = await _userRepository.GetByEmailAsync(normalizedEmail);
        if (user is null)
            return new Error("Auth.InvalidCredentials", "Invalid email or password.");

        if (user.IsDeleted ||
            !user.IsActive ||
            string.Equals(user.AccountStatus, "DELETED", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(user.AccountStatus, "SUSPENDED", StringComparison.OrdinalIgnoreCase))
        {
            return new Error("Auth.AccountInactive", "Account is deactivated or suspended.");
        }

        if (user.IsLocked && (!user.LockedUntil.HasValue || user.LockedUntil.Value > DateTime.UtcNow))
            return new Error("Auth.AccountLocked", user.LockedUntil.HasValue
                ? $"Account is locked until {user.LockedUntil.Value:u}."
                : "Account is locked by an administrator.");

        // Security: always re-verify Factor 1 (account password OR verified Google ID token bound to user.GoogleId).
        // Never issue tokens on the strength of a TOTP code alone.
        bool isPasswordCorrect = _argon2Service.VerifyPassword(request.Password, user.PasswordHash, user.PasswordSalt);
        if (!isPasswordCorrect &&
            !string.IsNullOrWhiteSpace(user.GoogleId) &&
            !string.IsNullOrWhiteSpace(request.Password) &&
            _googleTokenValidator is not null)
        {
            var googlePayload = await _googleTokenValidator.ValidateAsync(request.Password, cancellationToken);
            isPasswordCorrect = googlePayload is not null &&
                                string.Equals(googlePayload.Subject, user.GoogleId, StringComparison.Ordinal);
        }

        if (!isPasswordCorrect)
            return new Error("Auth.InvalidCredentials", "Invalid email or password.");

        if (string.IsNullOrEmpty(user.TotpSecret) || !user.TotpEnabled)
            return new Error("TwoFactor.NotEnabled", "Two-factor authentication is not enabled for this account.");

        // Anti-replay protection: prevent reusing the same TOTP code within its 90-second validity window.
        string cacheKey = $"totp_used:{user.Id}:{request.Code}";
        var isUsed = await _cacheService.GetAsync<bool>(cacheKey, cancellationToken);
        if (isUsed)
        {
            return new Error("TwoFactor.CodeAlreadyUsed", "This authentication code has already been used. Please wait for a new code.");
        }

        var plainTotpSecret = await WalletApp.Application.Auth.Commands.TwoFactor.TotpSecretProtector.UnprotectAsync(user.TotpSecret, _keyVaultService);
        if (!_totpService.VerifyCode(plainTotpSecret, request.Code))
        {
            // Brute-force protection: repeated wrong TOTP codes lock the account, using the same
            // threshold/duration as the password-based lockout in LoginCommandHandler.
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

        // Mark the TOTP code as used for 2 minutes to prevent replay attacks
        await _cacheService.SetAsync(cacheKey, true, TimeSpan.FromMinutes(2), cancellationToken);

        if (user.FailedLoginAttempts > 0 || user.IsLocked)
        {
            user.FailedLoginAttempts = 0;
            user.IsLocked = false;
            user.LockedUntil = null;
        }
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
