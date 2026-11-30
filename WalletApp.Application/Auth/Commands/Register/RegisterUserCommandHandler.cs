using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Events;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.Register;

internal sealed class RegisterUserCommandHandler
    : IRequestHandler<RegisterUserCommand, Result<AuthResponse>>
{
    private readonly IUserRepository _userRepository;
    private readonly IUserSessionRepository _sessionRepository;
    private readonly IArgon2Service _argon2Service;
    private readonly ITokenService _tokenService;
    private readonly IWalletService _walletService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly Microsoft.Extensions.Options.IOptions<WalletApp.Application.Common.Options.SignupOptions>? _signupOptions;
    private readonly IOtpService? _otpService;
    private readonly IOtpNotificationService? _otpNotificationService;
    private readonly ISignupSessionRepository? _signupSessionRepository;

    public RegisterUserCommandHandler(
        IUserRepository userRepository,
        IUserSessionRepository sessionRepository,
        IArgon2Service argon2Service,
        ITokenService tokenService,
        IWalletService walletService,
        IUnitOfWork unitOfWork,
        Microsoft.Extensions.Options.IOptions<WalletApp.Application.Common.Options.SignupOptions>? signupOptions = null,
        IOtpService? otpService = null,
        IOtpNotificationService? otpNotificationService = null,
        ISignupSessionRepository? signupSessionRepository = null)
    {
        _userRepository = userRepository;
        _sessionRepository = sessionRepository;
        _argon2Service = argon2Service;
        _tokenService = tokenService;
        _walletService = walletService;
        _unitOfWork = unitOfWork;
        _signupOptions = signupOptions;
        _otpService = otpService;
        _otpNotificationService = otpNotificationService;
        _signupSessionRepository = signupSessionRepository;
    }

    public async Task<Result<AuthResponse>> Handle(
        RegisterUserCommand request,
        CancellationToken cancellationToken)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        if (normalizedEmail.EndsWith("@walletapp.internal", StringComparison.OrdinalIgnoreCase))
            return new Error("User.InvalidEmail", "This email domain is reserved.");

        var existing = await _userRepository.GetByEmailAsync(normalizedEmail);
        if (existing is not null)
            return new Error("User.AlreadyExists", "Email is already registered.");

        var normalizedPhone = string.IsNullOrWhiteSpace(request.Phone) ? string.Empty : request.Phone.Trim();
        if (!string.IsNullOrEmpty(normalizedPhone))
        {
            var existingPhone = await _userRepository.GetByPhoneAsync(normalizedPhone);
            if (existingPhone is not null)
                return new Error("User.PhoneAlreadyExists", "Phone number is already registered.");
        }

        var salt = new byte[16];
        System.Security.Cryptography.RandomNumberGenerator.Fill(salt);
        var hash = _argon2Service.HashPassword(request.Password, salt);

        bool requireEmailOtp = _signupOptions?.Value.RequireEmailVerification == true &&
                               _otpService is not null &&
                               _otpNotificationService is not null;

        var user = new User
        {
            Email = normalizedEmail,
            Phone = normalizedPhone,
            PhoneVerified = false,
            FullName = request.FullName.Trim(),
            PasswordHash = hash,
            PasswordSalt = salt,
            IsActive = !requireEmailOtp,
            AccountStatus = requireEmailOtp ? "PENDING_VERIFICATION" : "ACTIVE",
            WalletActivated = !requireEmailOtp,
            EmailVerified = !requireEmailOtp,
            TermsAccepted = true,
            TermsAcceptedAt = DateTime.UtcNow,
            TermsVersion = "1.0",
            PrivacyPolicyAccepted = true,
            PrivacyPolicyAcceptedAt = DateTime.UtcNow,
            PrivacyPolicyVersion = "1.0",
            KycStatus = "PENDING",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        user.RaiseDomainEvent(UserRegisteredDomainEvent.Create(user.Id, user.Email, user.FullName));

        await _userRepository.AddAsync(user);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        // Create HD wallets for new user
        await _walletService.CreateHdWalletsForUserAsync(user);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        if (requireEmailOtp)
        {
            var code = await _otpService!.GenerateOtpAsync(user.Id, OtpPurpose.AccountActivation, request.IpAddress);
            await _otpNotificationService!.SendOtpAsync(user.Email, null, code, OtpPurpose.AccountActivation);

            string? onboardingSessionToken = null;
            if (_signupSessionRepository is not null)
            {
                onboardingSessionToken = Guid.NewGuid().ToString("N");
                await _signupSessionRepository.AddAsync(new SignupSession
                {
                    UserId = user.Id,
                    SessionToken = onboardingSessionToken,
                    Step = "EmailVerification",
                    ExpiresAt = DateTime.UtcNow.AddHours(2),
                    IpAddress = request.IpAddress
                });
                await _unitOfWork.SaveChangesAsync(cancellationToken);
            }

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
                TermsAccepted: true,
                SignupSessionToken: onboardingSessionToken);
        }

        var accessToken = _tokenService.GenerateAccessToken(user);
        var refreshToken = _tokenService.GenerateRefreshToken();
        var refreshHash = BCrypt.Net.BCrypt.HashPassword(refreshToken);

        var session = new UserSession
        {
            UserId = user.Id,
            RefreshTokenHash = refreshHash,
            IpAddress = string.IsNullOrWhiteSpace(request.IpAddress) ? "127.0.0.1" : request.IpAddress,
            ExpiresAt = DateTime.UtcNow.AddDays(7)
        };

        await _sessionRepository.AddAsync(session);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new AuthResponse(true, accessToken, refreshToken, user.Email, user.FullName, null, user.Id, user.KycStatus);
    }
}
