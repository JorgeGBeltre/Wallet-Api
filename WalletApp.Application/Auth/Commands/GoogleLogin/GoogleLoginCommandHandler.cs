using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Events;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.GoogleLogin;

internal sealed class GoogleLoginCommandHandler : IRequestHandler<GoogleLoginCommand, Result<AuthResponse>>
{
    private readonly IGoogleTokenValidator _googleTokenValidator;
    private readonly IUserRepository _userRepository;
    private readonly IUserSessionRepository _sessionRepository;
    private readonly ITokenService _tokenService;
    private readonly IWalletService _walletService;
    private readonly IArgon2Service _argon2Service;
    private readonly IOtpService _otpService;
    private readonly IOtpNotificationService _otpNotificationService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ISignupSessionRepository? _signupSessionRepository;

    public GoogleLoginCommandHandler(
        IGoogleTokenValidator googleTokenValidator,
        IUserRepository userRepository,
        IUserSessionRepository sessionRepository,
        ITokenService tokenService,
        IWalletService walletService,
        IArgon2Service argon2Service,
        IOtpService otpService,
        IOtpNotificationService otpNotificationService,
        IUnitOfWork unitOfWork,
        ISignupSessionRepository? signupSessionRepository = null)
    {
        _googleTokenValidator = googleTokenValidator;
        _userRepository = userRepository;
        _sessionRepository = sessionRepository;
        _tokenService = tokenService;
        _walletService = walletService;
        _argon2Service = argon2Service;
        _otpService = otpService;
        _otpNotificationService = otpNotificationService;
        _unitOfWork = unitOfWork;
        _signupSessionRepository = signupSessionRepository;
    }

    public async Task<Result<AuthResponse>> Handle(GoogleLoginCommand request, CancellationToken cancellationToken)
    {
        var payload = await _googleTokenValidator.ValidateAsync(request.IdToken, cancellationToken);
        if (payload is null)
            return new Error("Auth.InvalidGoogleToken", "Invalid Google token.");

        var user = await _userRepository.GetByGoogleIdAsync(payload.Subject)
                   ?? await _userRepository.GetByEmailAsync(payload.Email);

        if (user is null)
        {
            // Brand-new Google user (first sign-in). Create the account INACTIVE and email
            // a one-time code so we can confirm the address is real before issuing tokens.
            user = new User
            {
                Email = payload.Email.ToLowerInvariant(),
                FullName = payload.Name ?? payload.Email,
                GoogleId = payload.Subject,
                PasswordHash = string.Empty,
                PasswordSalt = Array.Empty<byte>(),
                AccountStatus = "AWAITING_GOOGLE_ACTIVATION",
                IsActive = false,
                KycStatus = "PENDING"
            };

            user.RaiseDomainEvent(UserRegisteredDomainEvent.Create(user.Id, user.Email, user.FullName));

            await _userRepository.AddAsync(user);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            await _walletService.CreateHdWalletsForUserAsync(user);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            // Generate + deliver the OTP (persisted by the OTP service). The client confirms
            // it via POST /api/v1/auth/activate, which activates the account and returns tokens.
            var code = await _otpService.GenerateOtpAsync(user.Id, OtpPurpose.AccountActivation, request.IpAddress);
            await _otpNotificationService.SendOtpAsync(
                user.Email,
                user.PhoneVerified && !string.IsNullOrWhiteSpace(user.Phone) ? user.Phone : null,
                code,
                OtpPurpose.AccountActivation);

            var newSessionToken = await CreateOnboardingSessionIfSupportedAsync(user.Id, request.IpAddress, cancellationToken);

            // Success with NO tokens: signals the client to show the email-confirmation (OTP) screen.
            return new AuthResponse(
                Success: true,
                AccessToken: null,
                RefreshToken: null,
                Email: user.Email,
                FullName: user.FullName,
                ErrorMessage: null,
                UserId: user.Id,
                KycStatus: user.KycStatus,
                AccountStatus: user.AccountStatus,
                OnboardingRequired: true,
                NextStep: "EmailVerification",
                SignupSessionToken: newSessionToken);
        }

        if (user.IsDeleted || user.AccountStatus is "DELETED" or "SUSPENDED")
            return new Error("Auth.AccountInactive", "Account is deactivated or suspended.");

        if (user.IsLocked && user.LockedUntil.HasValue && user.LockedUntil.Value > DateTime.UtcNow)
            return new Error("Auth.AccountLocked", $"Account is locked until {user.LockedUntil.Value:u}.");

        if (!user.IsActive)
        {
            if (string.Equals(user.AccountStatus, "AWAITING_GOOGLE_ACTIVATION", StringComparison.Ordinal))
            {
                var resendCode = await _otpService.GenerateOtpAsync(user.Id, OtpPurpose.AccountActivation, request.IpAddress);
                await _otpNotificationService.SendOtpAsync(
                    user.Email,
                    user.PhoneVerified && !string.IsNullOrWhiteSpace(user.Phone) ? user.Phone : null,
                    resendCode,
                    OtpPurpose.AccountActivation);
                var resendSessionToken = await CreateOnboardingSessionIfSupportedAsync(user.Id, request.IpAddress, cancellationToken);
                await _unitOfWork.SaveChangesAsync(cancellationToken);
                return new AuthResponse(
                    Success: true,
                    AccessToken: null,
                    RefreshToken: null,
                    Email: user.Email,
                    FullName: user.FullName,
                    ErrorMessage: null,
                    UserId: user.Id,
                    KycStatus: user.KycStatus,
                    AccountStatus: user.AccountStatus,
                    OnboardingRequired: true,
                    NextStep: "EmailVerification",
                    SignupSessionToken: resendSessionToken);
            }

            return new Error("Auth.AccountInactive", "Account is deactivated or pending activation.");
        }

        if (string.IsNullOrEmpty(user.GoogleId))
        {
            // Existing (already-verified) account found by email — link Google and sign in.
            user.GoogleId = payload.Subject;
        }

        user.FailedLoginAttempts = 0;
        user.IsLocked = false;
        user.LockedUntil = null;
        user.LastLoginAt = DateTime.UtcNow;
        user.LastLoginIp = request.IpAddress;
        _userRepository.Update(user);

        if (user.TotpEnabled)
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return new AuthResponse(
                Success: true,
                AccessToken: null,
                RefreshToken: null,
                Email: user.Email,
                FullName: user.FullName,
                ErrorMessage: null,
                UserId: user.Id,
                KycStatus: user.KycStatus,
                RequiresTwoFactor: true);
        }

        var accessToken = _tokenService.GenerateAccessToken(user);
        var refreshToken = _tokenService.GenerateRefreshToken();
        var refreshHash = BCrypt.Net.BCrypt.HashPassword(refreshToken);

        var session = new UserSession
        {
            UserId = user.Id,
            RefreshTokenHash = refreshHash,
            IpAddress = request.IpAddress,
            ExpiresAt = DateTime.UtcNow.AddDays(7)
        };

        await _sessionRepository.AddAsync(session);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new AuthResponse(true, accessToken, refreshToken, user.Email, user.FullName, null, user.Id, user.KycStatus);
    }

    private async Task<string?> CreateOnboardingSessionIfSupportedAsync(
        Guid userId,
        string? ipAddress,
        CancellationToken cancellationToken)
    {
        if (_signupSessionRepository is null)
            return null;

        var sessionToken = Guid.NewGuid().ToString("N");
        var onboardingSession = new SignupSession
        {
            UserId = userId,
            SessionToken = sessionToken,
            Step = "EmailVerification",
            ExpiresAt = DateTime.UtcNow.AddHours(2),
            IpAddress = ipAddress
        };

        await _signupSessionRepository.AddAsync(onboardingSession);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return sessionToken;
    }
}
