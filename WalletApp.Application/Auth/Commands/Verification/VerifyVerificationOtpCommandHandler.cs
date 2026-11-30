using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.Extensions.Logging;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.Verification;

public sealed class VerifyVerificationOtpCommandHandler
    : IRequestHandler<VerifyVerificationOtpCommand, Result<SignupSessionResponse>>
{
    private readonly IUserRepository _userRepository;
    private readonly ISignupSessionRepository _signupSessionRepository;
    private readonly IOtpService _otpService;
    private readonly IAccountActivationService _activationService;
    private readonly IAuditLogRepository _auditLogRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<VerifyVerificationOtpCommandHandler> _logger;
    private readonly IFirebasePhoneTokenValidator? _firebasePhoneValidator;

    public VerifyVerificationOtpCommandHandler(
        IUserRepository userRepository,
        ISignupSessionRepository signupSessionRepository,
        IOtpService otpService,
        IAccountActivationService activationService,
        IAuditLogRepository auditLogRepository,
        IUnitOfWork unitOfWork,
        ILogger<VerifyVerificationOtpCommandHandler> logger,
        IFirebasePhoneTokenValidator? firebasePhoneValidator = null)
    {
        _userRepository = userRepository;
        _signupSessionRepository = signupSessionRepository;
        _otpService = otpService;
        _activationService = activationService;
        _auditLogRepository = auditLogRepository;
        _unitOfWork = unitOfWork;
        _logger = logger;
        _firebasePhoneValidator = firebasePhoneValidator;
    }

    public async Task<Result<SignupSessionResponse>> Handle(
        VerifyVerificationOtpCommand request,
        CancellationToken cancellationToken)
    {
        User? user = null;
        SignupSession? session = null;

        if (!string.IsNullOrWhiteSpace(request.SessionToken))
        {
            session = await _signupSessionRepository.GetByTokenAsync(request.SessionToken);
            if (session is null || session.IsCompleted || session.ExpiresAt <= DateTime.UtcNow)
                return new Error("Session.Expired", "Onboarding session is invalid, expired, or already completed.");

            user = await _userRepository.GetByIdAsync(session.UserId);
        }

        if (user == null && !string.IsNullOrWhiteSpace(request.Email))
        {
            user = await _userRepository.GetByEmailAsync(request.Email.Trim().ToLowerInvariant());
        }

        if (user == null && !string.IsNullOrWhiteSpace(request.Phone))
        {
            user = await _userRepository.GetByPhoneAsync(request.Phone.Trim());
        }

        if (user == null || user.IsDeleted || string.Equals(user.AccountStatus, "DELETED", StringComparison.OrdinalIgnoreCase))
            return new Error("User.NotFound", "User or onboarding session not found.");

        if (user.IsLocked && user.LockedUntil.HasValue && user.LockedUntil.Value > DateTime.UtcNow)
            return new Error("Auth.AccountLocked", $"Account is locked until {user.LockedUntil.Value:u}.");

        if (session is null && user.IsActive)
            return new Error("Auth.SessionRequired", "A valid onboarding session token is required.");

        var isPhone = string.Equals(request.Purpose, "PHONE", StringComparison.OrdinalIgnoreCase);
        var purpose = isPhone ? OtpPurpose.PhoneVerification : OtpPurpose.EmailVerification;

        bool isValid = await _otpService.VerifyOtpAsync(user.Id, purpose, request.Code)
                       || (!isPhone && await _otpService.VerifyOtpAsync(user.Id, OtpPurpose.AccountActivation, request.Code));

        // Optional Firebase Phone ID token verification when configured via Authentication:Firebase:ProjectId
        if (!isValid && isPhone && _firebasePhoneValidator is not null && !string.IsNullOrWhiteSpace(user.Phone))
        {
            var verifiedFirebasePhone = await _firebasePhoneValidator.ValidatePhoneAsync(request.Code, cancellationToken);
            if (!string.IsNullOrWhiteSpace(verifiedFirebasePhone) &&
                string.Equals(verifiedFirebasePhone.Trim(), user.Phone.Trim(), StringComparison.Ordinal))
            {
                isValid = true;
            }
        }

        if (!isValid)
        {
            await _auditLogRepository.AddAsync(new AuditLog
            {
                UserId = user.Id,
                Action = isPhone ? "PHONE_VERIFICATION_FAILED" : "EMAIL_VERIFICATION_FAILED",
                IpAddress = request.IpAddress,
                Metadata = $"Verification failed for user {user.Id}",
                Severity = "WARNING",
                CreatedAt = DateTime.UtcNow
            });
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            return new Error("Otp.Invalid", "Invalid or expired verification code.");
        }

        if (isPhone)
        {
            user.PhoneVerified = true;
            user.PhoneVerifiedAt = DateTime.UtcNow;
        }
        else
        {
            user.EmailVerified = true;
            user.EmailVerifiedAt = DateTime.UtcNow;
            user.EmailVerificationMethod = "OTP";
        }

        user.UpdatedAt = DateTime.UtcNow;
        _userRepository.Update(user);

        var nextStep = _activationService.GetNextOnboardingStep(user);

        if (session != null)
        {
            session.Step = session.Step == "PHONE_REAUTH_REQUIRED" ? "VERIFIED_READY" : nextStep;
            _signupSessionRepository.Update(session);
        }

        await _auditLogRepository.AddAsync(new AuditLog
        {
            UserId = user.Id,
            Action = isPhone ? "PHONE_VERIFICATION_SUCCEEDED" : "EMAIL_VERIFICATION_SUCCEEDED",
            IpAddress = request.IpAddress,
            Metadata = $"Verification succeeded for user {user.Id}. Next step: {nextStep}",
            Severity = "INFO",
            CreatedAt = DateTime.UtcNow
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Verification succeeded for user {UserId}. Next step: {NextStep}", user.Id, nextStep);

        return new SignupSessionResponse(
            Success: true,
            SessionToken: request.SessionToken,
            AccountStatus: user.AccountStatus,
            NextStep: nextStep,
            EmailVerified: user.EmailVerified,
            PhoneVerified: user.PhoneVerified,
            TermsAccepted: user.TermsAccepted,
            WalletActivated: user.WalletActivated,
            MaskedEmail: MaskEmail(user.Email),
            MaskedPhone: MaskPhone(user.Phone),
            UserId: user.Id,
            Message: isPhone ? "Phone verified successfully." : "Email verified successfully.");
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
