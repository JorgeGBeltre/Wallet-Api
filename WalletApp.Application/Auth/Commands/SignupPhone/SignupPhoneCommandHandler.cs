using System;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.Extensions.Logging;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Events;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.SignupPhone;

public sealed class SignupPhoneCommandHandler
    : IRequestHandler<SignupPhoneCommand, Result<SignupSessionResponse>>
{
    private readonly IUserRepository _userRepository;
    private readonly ISignupSessionRepository _signupSessionRepository;
    private readonly IArgon2Service _argon2Service;
    private readonly IOtpService _otpService;
    private readonly IOtpNotificationService _otpNotificationService;
    private readonly IAccountActivationService _activationService;
    private readonly IAuditLogRepository _auditLogRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<SignupPhoneCommandHandler> _logger;

    public SignupPhoneCommandHandler(
        IUserRepository userRepository,
        ISignupSessionRepository signupSessionRepository,
        IArgon2Service argon2Service,
        IOtpService otpService,
        IOtpNotificationService otpNotificationService,
        IAccountActivationService activationService,
        IAuditLogRepository auditLogRepository,
        IUnitOfWork unitOfWork,
        ILogger<SignupPhoneCommandHandler> logger)
    {
        _userRepository = userRepository;
        _signupSessionRepository = signupSessionRepository;
        _argon2Service = argon2Service;
        _otpService = otpService;
        _otpNotificationService = otpNotificationService;
        _activationService = activationService;
        _auditLogRepository = auditLogRepository;
        _unitOfWork = unitOfWork;
        _logger = logger;
    }

    public async Task<Result<SignupSessionResponse>> Handle(
        SignupPhoneCommand request,
        CancellationToken cancellationToken)
    {
        var normalizedPhone = request.Phone.Trim();
        var existing = await _userRepository.GetByPhoneAsync(normalizedPhone);

        if (existing is not null)
        {
            bool isPhoneAccount = (string.IsNullOrWhiteSpace(existing.PasswordHash)
                                   || existing.Email.EndsWith("@walletapp.internal", StringComparison.OrdinalIgnoreCase))
                                  && string.IsNullOrWhiteSpace(existing.GoogleId);

            if (!existing.IsActive && !existing.PhoneVerified && !isPhoneAccount)
            {
                // Detach unverified phone squatted by an unactivated email/OAuth account so the real phone owner can register cleanly.
                existing.Phone = string.Empty;
                existing.UpdatedAt = DateTime.UtcNow;
                _userRepository.Update(existing);
                existing = null;
            }
        }

        if (existing is not null)
        {
            if (existing.IsDeleted ||
                string.Equals(existing.AccountStatus, "DELETED", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(existing.AccountStatus, "SUSPENDED", StringComparison.OrdinalIgnoreCase))
            {
                return new Error("Auth.AccountInactive", "Account is deactivated or suspended.");
            }

            if (existing.IsLocked && (!existing.LockedUntil.HasValue || existing.LockedUntil.Value > DateTime.UtcNow))
                return new Error("Auth.AccountLocked", existing.LockedUntil.HasValue
                    ? $"Account is locked until {existing.LockedUntil.Value:u}."
                    : "Account is locked.");

            if (existing.IsActive)
            {
                bool isPhoneAccount = (string.IsNullOrWhiteSpace(existing.PasswordHash)
                                       || existing.Email.EndsWith("@walletapp.internal", StringComparison.OrdinalIgnoreCase))
                                      && string.IsNullOrWhiteSpace(existing.GoogleId);

                if (!existing.PhoneVerified || existing.TotpEnabled || !isPhoneAccount)
                {
                    return new Error(
                        "Auth.UsePrimarySignIn",
                        "This phone number is linked to an account that requires email/password or two-factor authentication.");
                }
            }

            // Always require a fresh Phone OTP verification even for existing active accounts (prevents unauthenticated ATO).
            var existingOtp = await _otpService.GenerateOtpAsync(existing.Id, OtpPurpose.PhoneVerification, request.IpAddress);
            await _otpNotificationService.SendOtpAsync(existing.Email, existing.Phone, existingOtp, OtpPurpose.PhoneVerification);

            var existingSessionToken = Guid.NewGuid().ToString("N");
            var existingStep = existing.IsActive
                ? "PHONE_REAUTH_REQUIRED"
                : _activationService.GetNextOnboardingStep(existing);

            var existingSession = new SignupSession
            {
                UserId = existing.Id,
                SessionToken = existingSessionToken,
                Step = existingStep,
                ExpiresAt = DateTime.UtcNow.AddHours(2),
                IpAddress = request.IpAddress
            };

            await _signupSessionRepository.AddAsync(existingSession);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            return new SignupSessionResponse(
                Success: true,
                SessionToken: existingSessionToken,
                AccountStatus: existing.AccountStatus,
                NextStep: existingSession.Step,
                EmailVerified: existing.EmailVerified,
                PhoneVerified: existing.PhoneVerified,
                TermsAccepted: existing.TermsAccepted,
                WalletActivated: existing.WalletActivated,
                MaskedEmail: MaskEmail(existing.Email),
                MaskedPhone: MaskPhone(existing.Phone),
                UserId: existing.Id,
                Message: existing.IsActive
                    ? "Verification code sent to your phone."
                    : "Pending account verification resumed.");
        }

        string normalizedEmail;
        if (string.IsNullOrWhiteSpace(request.Email))
        {
            normalizedEmail = $"phone_{normalizedPhone.Replace("+", "")}@walletapp.internal";
        }
        else
        {
            normalizedEmail = request.Email.Trim().ToLowerInvariant();
            if (normalizedEmail.EndsWith("@walletapp.internal", StringComparison.OrdinalIgnoreCase))
                return new Error("User.InvalidEmail", "This email domain is reserved.");

            var existingEmailOwner = await _userRepository.GetByEmailAsync(normalizedEmail);
            if (existingEmailOwner is not null)
                return new Error("User.AlreadyExists", "Email is already registered.");
        }

        var user = new User
        {
            Phone = normalizedPhone,
            Email = normalizedEmail,
            FullName = request.FullName?.Trim() ?? normalizedPhone,
            PasswordHash = string.Empty,
            PasswordSalt = Array.Empty<byte>(),
            AccountStatus = "PENDING_VERIFICATION",
            IsActive = false,
            EmailVerified = false,
            PhoneVerified = false,
            TermsAccepted = false,
            WalletActivated = false,
            KycStatus = "PENDING",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        user.RaiseDomainEvent(UserRegisteredDomainEvent.Create(user.Id, user.Email, user.FullName));
        await _userRepository.AddAsync(user);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        // Generate and deliver phone OTP
        var otp = await _otpService.GenerateOtpAsync(user.Id, OtpPurpose.PhoneVerification, request.IpAddress);
        await _otpNotificationService.SendOtpAsync(user.Email, user.Phone, otp, OtpPurpose.PhoneVerification);

        // Create onboarding session
        var sessionToken = Guid.NewGuid().ToString("N");
        var nextStep = _activationService.GetNextOnboardingStep(user);
        var signupSession = new SignupSession
        {
            UserId = user.Id,
            SessionToken = sessionToken,
            Step = nextStep,
            ExpiresAt = DateTime.UtcNow.AddHours(2),
            IpAddress = request.IpAddress
        };

        await _signupSessionRepository.AddAsync(signupSession);

        await _auditLogRepository.AddAsync(new AuditLog
        {
            UserId = user.Id,
            Action = "SIGNUP_STARTED_PHONE",
            IpAddress = request.IpAddress,
            Metadata = $"Signup started with Phone for user {user.Id}",
            Severity = "INFO",
            CreatedAt = DateTime.UtcNow
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Signup started with phone for user {UserId}. Next step: {NextStep}", user.Id, nextStep);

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
            Message: "Account created as pending verification. Please verify your phone.");
    }

    private static string? MaskEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@') || email.EndsWith("@walletapp.internal"))
            return null;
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
