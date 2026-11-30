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

namespace WalletApp.Application.Auth.Commands.SignupEmail;

public sealed class SignupEmailCommandHandler
    : IRequestHandler<SignupEmailCommand, Result<SignupSessionResponse>>
{
    private readonly IUserRepository _userRepository;
    private readonly ISignupSessionRepository _signupSessionRepository;
    private readonly IArgon2Service _argon2Service;
    private readonly IOtpService _otpService;
    private readonly IOtpNotificationService _otpNotificationService;
    private readonly IAccountActivationService _activationService;
    private readonly IAuditLogRepository _auditLogRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<SignupEmailCommandHandler> _logger;

    public SignupEmailCommandHandler(
        IUserRepository userRepository,
        ISignupSessionRepository signupSessionRepository,
        IArgon2Service argon2Service,
        IOtpService otpService,
        IOtpNotificationService otpNotificationService,
        IAccountActivationService activationService,
        IAuditLogRepository auditLogRepository,
        IUnitOfWork unitOfWork,
        ILogger<SignupEmailCommandHandler> logger)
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
        SignupEmailCommand request,
        CancellationToken cancellationToken)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var existing = await _userRepository.GetByEmailAsync(normalizedEmail);
        if (existing is not null)
        {
            if (existing.IsDeleted || existing.AccountStatus is "DELETED" or "SUSPENDED")
                return new Error("Auth.AccountInactive", "This account cannot be registered.");

            if (existing.IsLocked && existing.LockedUntil.HasValue && existing.LockedUntil.Value > DateTime.UtcNow)
                return new Error("Auth.AccountLocked", $"Account is locked until {existing.LockedUntil.Value:u}.");

            // If already verified/active, return conflict
            if (existing.IsActive || existing.AccountStatus != "PENDING_VERIFICATION")
            {
                return new Error("User.AlreadyExists", "Email is already registered.");
            }

            // Security: require proof of the original password before issuing a new onboarding session
            // or disclosing masked PII on a pending email account.
            bool hasPassword = !string.IsNullOrWhiteSpace(existing.PasswordHash) && existing.PasswordSalt is { Length: > 0 };
            if (!hasPassword || !_argon2Service.VerifyPassword(request.Password, existing.PasswordHash, existing.PasswordSalt))
            {
                return new Error("User.AlreadyExists", "Email is already registered.");
            }

            // User is pending verification — reuse pending user & send new verification OTP
            var pendingOtp = await _otpService.GenerateOtpAsync(existing.Id, OtpPurpose.EmailVerification, request.IpAddress);
            var existingVerifiedPhone = existing.PhoneVerified && !string.IsNullOrWhiteSpace(existing.Phone) ? existing.Phone : null;
            await _otpNotificationService.SendOtpAsync(existing.Email, existingVerifiedPhone, pendingOtp, OtpPurpose.EmailVerification);

            var existingSessionToken = Guid.NewGuid().ToString("N");
            var existingSession = new SignupSession
            {
                UserId = existing.Id,
                SessionToken = existingSessionToken,
                Step = _activationService.GetNextOnboardingStep(existing),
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
                Message: "Pending account verification resumed. An email verification code was sent.");
        }

        var salt = new byte[16];
        RandomNumberGenerator.Fill(salt);
        var hash = _argon2Service.HashPassword(request.Password, salt);

        var user = new User
        {
            Email = normalizedEmail,
            Phone = request.Phone?.Trim() ?? string.Empty,
            FullName = request.FullName.Trim(),
            PasswordHash = hash,
            PasswordSalt = salt,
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

        // Generate and deliver email OTP (do not send SMS to unverified phone)
        var otp = await _otpService.GenerateOtpAsync(user.Id, OtpPurpose.EmailVerification, request.IpAddress);
        await _otpNotificationService.SendOtpAsync(user.Email, null, otp, OtpPurpose.EmailVerification);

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
            Action = "SIGNUP_STARTED_EMAIL",
            IpAddress = request.IpAddress,
            Metadata = $"Signup started with Email for user {user.Id}",
            Severity = "INFO",
            CreatedAt = DateTime.UtcNow
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Signup started with email for user {UserId}. Next step: {NextStep}", user.Id, nextStep);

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
            Message: "Account created as pending verification. Please verify your email.");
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
