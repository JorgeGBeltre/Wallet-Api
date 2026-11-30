using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.Login;

internal sealed class LoginCommandHandler : IRequestHandler<LoginCommand, Result<AuthResponse>>
{
    private readonly IUserRepository _userRepository;
    private readonly IUserSessionRepository _sessionRepository;
    private readonly ISignupSessionRepository _signupSessionRepository;
    private readonly IAccountActivationService _activationService;
    private readonly IArgon2Service _argon2Service;
    private readonly ITokenService _tokenService;
    private readonly IOtpService _otpService;
    private readonly IOtpNotificationService _otpNotificationService;
    private readonly IAuditLogRepository _auditLogRepository;
    private readonly IUnitOfWork _unitOfWork;

    public LoginCommandHandler(
        IUserRepository userRepository,
        IUserSessionRepository sessionRepository,
        ISignupSessionRepository signupSessionRepository,
        IAccountActivationService activationService,
        IArgon2Service argon2Service,
        ITokenService tokenService,
        IOtpService otpService,
        IOtpNotificationService otpNotificationService,
        IAuditLogRepository auditLogRepository,
        IUnitOfWork unitOfWork)
    {
        _userRepository = userRepository;
        _sessionRepository = sessionRepository;
        _signupSessionRepository = signupSessionRepository;
        _activationService = activationService;
        _argon2Service = argon2Service;
        _tokenService = tokenService;
        _otpService = otpService;
        _otpNotificationService = otpNotificationService;
        _auditLogRepository = auditLogRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result<AuthResponse>> Handle(LoginCommand request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByEmailAsync(request.Email.Trim().ToLowerInvariant());
        if (user is null || user.IsDeleted || user.AccountStatus == "DELETED")
            return new Error("Auth.InvalidCredentials", "Invalid email or password.");

        if (user.IsLocked && user.LockedUntil.HasValue && user.LockedUntil.Value > DateTime.UtcNow)
            return new Error("Auth.AccountLocked",
                $"Account is locked until {user.LockedUntil.Value:u}.");

        bool isPasswordCorrect = _argon2Service.VerifyPassword(request.Password, user.PasswordHash, user.PasswordSalt);
        if (!isPasswordCorrect)
        {
            user.FailedLoginAttempts++;
            if (user.FailedLoginAttempts >= 5)
            {
                user.IsLocked = true;
                user.LockedUntil = DateTime.UtcNow.AddMinutes(15);
            }
            _userRepository.Update(user);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return new Error("Auth.InvalidCredentials", "Invalid email or password.");
        }

        if (!user.IsActive || user.AccountStatus == "PENDING_VERIFICATION")
        {
            if (user.AccountStatus is not ("PENDING_VERIFICATION" or "AWAITING_GOOGLE_ACTIVATION"))
            {
                return new Error("Auth.AccountInactive", "Account is deactivated.");
            }

            var nextStep = _activationService.GetNextOnboardingStep(user);
            if (!user.EmailVerified)
            {
                var otp = await _otpService.GenerateOtpAsync(user.Id, Domain.Enums.OtpPurpose.EmailVerification, request.IpAddress);
                await _otpNotificationService.SendOtpAsync(user.Email, user.PhoneVerified ? user.Phone : null, otp, Domain.Enums.OtpPurpose.EmailVerification);
            }
            else if (!user.PhoneVerified && !string.IsNullOrWhiteSpace(user.Phone))
            {
                var otp = await _otpService.GenerateOtpAsync(user.Id, Domain.Enums.OtpPurpose.PhoneVerification, request.IpAddress);
                await _otpNotificationService.SendOtpAsync(null, user.Phone, otp, Domain.Enums.OtpPurpose.PhoneVerification);
            }

            var signupSession = new SignupSession
            {
                UserId = user.Id,
                SessionToken = Guid.NewGuid().ToString("N"),
                Step = nextStep,
                ExpiresAt = DateTime.UtcNow.AddHours(2),
                IpAddress = request.IpAddress
            };
            await _signupSessionRepository.AddAsync(signupSession);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            return new AuthResponse(
                Success: true,
                AccessToken: null,
                RefreshToken: null,
                Email: user.Email,
                FullName: user.FullName,
                ErrorMessage: "Account requires onboarding verification.",
                UserId: user.Id,
                KycStatus: user.KycStatus,
                RequiresTwoFactor: false,
                AccountStatus: user.AccountStatus,
                OnboardingRequired: true,
                NextStep: nextStep,
                EmailVerified: user.EmailVerified,
                PhoneVerified: user.PhoneVerified,
                TermsAccepted: user.TermsAccepted,
                WalletActivated: user.WalletActivated,
                SignupSessionToken: signupSession.SessionToken);
        }

        user.FailedLoginAttempts = 0;
        user.IsLocked = false;
        user.LockedUntil = null;
        user.LastLoginAt = DateTime.UtcNow;
        user.LastLoginIp = request.IpAddress;
        _userRepository.Update(user);

        if (user.TotpEnabled)
        {
            // Password is correct, but the account has TOTP 2FA enabled: do NOT issue tokens or
            // create a session yet. The client must call /auth/login/verify-2fa with a valid code.
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return new AuthResponse(true, null, null, user.Email, user.FullName, null, user.Id, user.KycStatus, RequiresTwoFactor: true);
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
        await _auditLogRepository.AddAsync(new AuditLog
        {
            UserId = user.Id,
            Action = "USER_LOGIN",
            IpAddress = request.IpAddress,
            Metadata = $"Successful login from IP: {request.IpAddress}",
            Severity = "INFO",
            CreatedAt = DateTime.UtcNow
        });
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new AuthResponse(true, accessToken, refreshToken, user.Email, user.FullName, null, user.Id, user.KycStatus);
    }
}
