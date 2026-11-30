using System;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WalletApp.Application.Common.Options;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Events;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.SignupGoogle;

public sealed class SignupGoogleCommandHandler
    : IRequestHandler<SignupGoogleCommand, Result<SignupSessionResponse>>
{
    private readonly IGoogleTokenValidator _googleTokenValidator;
    private readonly IUserRepository _userRepository;
    private readonly ISignupSessionRepository _signupSessionRepository;
    private readonly IArgon2Service _argon2Service;
    private readonly IOtpService _otpService;
    private readonly IOtpNotificationService _otpNotificationService;
    private readonly IAccountActivationService _activationService;
    private readonly IAuditLogRepository _auditLogRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly SignupOptions _signupOptions;
    private readonly ILogger<SignupGoogleCommandHandler> _logger;

    public SignupGoogleCommandHandler(
        IGoogleTokenValidator googleTokenValidator,
        IUserRepository userRepository,
        ISignupSessionRepository signupSessionRepository,
        IArgon2Service argon2Service,
        IOtpService otpService,
        IOtpNotificationService otpNotificationService,
        IAccountActivationService activationService,
        IAuditLogRepository auditLogRepository,
        IUnitOfWork unitOfWork,
        IOptions<SignupOptions> signupOptions,
        ILogger<SignupGoogleCommandHandler> logger)
    {
        _googleTokenValidator = googleTokenValidator;
        _userRepository = userRepository;
        _signupSessionRepository = signupSessionRepository;
        _argon2Service = argon2Service;
        _otpService = otpService;
        _otpNotificationService = otpNotificationService;
        _activationService = activationService;
        _auditLogRepository = auditLogRepository;
        _unitOfWork = unitOfWork;
        _signupOptions = signupOptions.Value;
        _logger = logger;
    }

    public async Task<Result<SignupSessionResponse>> Handle(
        SignupGoogleCommand request,
        CancellationToken cancellationToken)
    {
        var payload = await _googleTokenValidator.ValidateAsync(request.IdToken, cancellationToken);
        if (payload is null)
            return new Error("Auth.InvalidGoogleToken", "Invalid Google token.");

        var normalizedEmail = payload.Email.Trim().ToLowerInvariant();
        var user = await _userRepository.GetByGoogleSubjectAsync(payload.Subject)
                   ?? await _userRepository.GetByGoogleIdAsync(payload.Subject)
                   ?? await _userRepository.GetByEmailAsync(normalizedEmail);

        if (user is null)
        {
            // Create pending account without a user-chosen password
            user = new User
            {
                Email = normalizedEmail,
                FullName = payload.Name ?? normalizedEmail,
                GoogleId = payload.Subject,
                GoogleSubject = payload.Subject,
                GoogleVerified = true,
                GoogleVerifiedAt = DateTime.UtcNow,
                PasswordHash = string.Empty,
                PasswordSalt = Array.Empty<byte>(),
                AccountStatus = "PENDING_VERIFICATION",
                IsActive = false,
                PhoneVerified = false,
                TermsAccepted = false,
                WalletActivated = false,
                KycStatus = "PENDING",
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            if (!_signupOptions.RequireEmailVerificationForGoogle)
            {
                user.EmailVerified = true;
                user.EmailVerifiedAt = DateTime.UtcNow;
                user.EmailVerificationMethod = "GOOGLE";
            }

            user.RaiseDomainEvent(UserRegisteredDomainEvent.Create(user.Id, user.Email, user.FullName));
            await _userRepository.AddAsync(user);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        else
        {
            if (user.IsDeleted || user.AccountStatus is "DELETED" or "SUSPENDED")
                return new Error("Auth.AccountInactive", "Account is deactivated.");

            if (user.IsLocked && user.LockedUntil.HasValue && user.LockedUntil.Value > DateTime.UtcNow)
                return new Error("Auth.AccountLocked", $"Account is locked until {user.LockedUntil.Value:u}.");

            if (user.IsActive)
                return new Error("Auth.AlreadyActive", "Account is already active. Please sign in with Google.");

            // Link Google Subject and audit
            if (string.IsNullOrEmpty(user.GoogleSubject) || string.IsNullOrEmpty(user.GoogleId))
            {
                user.GoogleId = payload.Subject;
                user.GoogleSubject = payload.Subject;
                user.GoogleVerified = true;
                user.GoogleVerifiedAt = DateTime.UtcNow;
                if (!_signupOptions.RequireEmailVerificationForGoogle && !user.EmailVerified)
                {
                    user.EmailVerified = true;
                    user.EmailVerifiedAt = DateTime.UtcNow;
                    user.EmailVerificationMethod = "GOOGLE";
                }
                user.UpdatedAt = DateTime.UtcNow;
                _userRepository.Update(user);
                await _unitOfWork.SaveChangesAsync(cancellationToken);
            }
        }

        // Check if email OTP is explicitly required for Google users
        if (_signupOptions.RequireEmailVerificationForGoogle && !user.EmailVerified)
        {
            var otp = await _otpService.GenerateOtpAsync(user.Id, OtpPurpose.EmailVerification, request.IpAddress);
            await _otpNotificationService.SendOtpAsync(user.Email, user.Phone, otp, OtpPurpose.EmailVerification);
        }

        // Evaluate activation
        if (_activationService.CanActivateWallet(user))
        {
            await _activationService.EvaluateAndActivateAsync(user, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        var sessionToken = Guid.NewGuid().ToString("N");
        var nextStep = _activationService.GetNextOnboardingStep(user);

        var signupSession = new SignupSession
        {
            UserId = user.Id,
            SessionToken = sessionToken,
            Step = nextStep,
            ExpiresAt = DateTime.UtcNow.AddHours(2),
            IpAddress = request.IpAddress,
            IsCompleted = user.WalletActivated
        };

        await _signupSessionRepository.AddAsync(signupSession);

        await _auditLogRepository.AddAsync(new AuditLog
        {
            UserId = user.Id,
            Action = "GOOGLE_AUTH_ONBOARDING",
            IpAddress = request.IpAddress,
            Metadata = $"Google OAuth processed for user {user.Id}. Next step: {nextStep}",
            Severity = "INFO",
            CreatedAt = DateTime.UtcNow
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Google onboarding processed for user {UserId}. Next step: {NextStep}", user.Id, nextStep);

        return new SignupSessionResponse(
            Success: true,
            SessionToken: sessionToken,
            AccountStatus: user.AccountStatus,
            NextStep: nextStep,
            EmailVerified: user.EmailVerified,
            PhoneVerified: user.PhoneVerified,
            TermsAccepted: user.TermsAccepted,
            WalletActivated: user.WalletActivated,
            MaskedEmail: MaskEmail(user.Email),
            MaskedPhone: MaskPhone(user.Phone),
            UserId: user.Id,
            Message: user.WalletActivated
                ? "Wallet activated successfully."
                : "Google identity verified. Please complete remaining onboarding steps.");
    }

    private static string? MaskEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@'))
            return email;
        var parts = email.Split('@');
        var name = parts[0];
        var domain = parts[1];
        if (name.Length <= 2)
            return $"{name[0]}***@{domain}";
        return $"{name[..2]}***@{domain}";
    }

    private static string? MaskPhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
            return null;
        if (phone.Length < 7)
            return phone;
        return $"{phone[..3]} *** *** {phone[^4..]}";
    }
}
