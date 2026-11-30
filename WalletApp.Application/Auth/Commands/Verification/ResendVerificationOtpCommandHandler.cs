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

public sealed class ResendVerificationOtpCommandHandler
    : IRequestHandler<ResendVerificationOtpCommand, Result<SignupSessionResponse>>
{
    private readonly IUserRepository _userRepository;
    private readonly ISignupSessionRepository _signupSessionRepository;
    private readonly IOtpService _otpService;
    private readonly IOtpNotificationService _otpNotificationService;
    private readonly IAccountActivationService _activationService;
    private readonly IAuditLogRepository _auditLogRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<ResendVerificationOtpCommandHandler> _logger;

    public ResendVerificationOtpCommandHandler(
        IUserRepository userRepository,
        ISignupSessionRepository signupSessionRepository,
        IOtpService otpService,
        IOtpNotificationService otpNotificationService,
        IAccountActivationService activationService,
        IAuditLogRepository auditLogRepository,
        IUnitOfWork unitOfWork,
        ILogger<ResendVerificationOtpCommandHandler> logger)
    {
        _userRepository = userRepository;
        _signupSessionRepository = signupSessionRepository;
        _otpService = otpService;
        _otpNotificationService = otpNotificationService;
        _activationService = activationService;
        _auditLogRepository = auditLogRepository;
        _unitOfWork = unitOfWork;
        _logger = logger;
    }

    public async Task<Result<SignupSessionResponse>> Handle(
        ResendVerificationOtpCommand request,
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

        OtpPurpose purpose;
        bool isPhone = false;

        if (string.Equals(request.Purpose, "PHONE", StringComparison.OrdinalIgnoreCase))
        {
            purpose = OtpPurpose.PhoneVerification;
            isPhone = true;
        }
        else if (string.Equals(request.Purpose, "EMAIL", StringComparison.OrdinalIgnoreCase))
        {
            purpose = OtpPurpose.EmailVerification;
            isPhone = false;
        }
        else
        {
            // Auto-detect based on pending step
            var nextStep = _activationService.GetNextOnboardingStep(user);
            if (nextStep == "PhoneVerification" || (!user.PhoneVerified && user.EmailVerified))
            {
                purpose = OtpPurpose.PhoneVerification;
                isPhone = true;
            }
            else
            {
                purpose = OtpPurpose.EmailVerification;
                isPhone = false;
            }
        }

        var otp = await _otpService.GenerateOtpAsync(user.Id, purpose, request.IpAddress);

        if (isPhone)
        {
            await _otpNotificationService.SendOtpAsync(null, user.Phone, otp, purpose);
        }
        else
        {
            await _otpNotificationService.SendOtpAsync(user.Email, null, otp, purpose);
        }

        await _auditLogRepository.AddAsync(new AuditLog
        {
            UserId = user.Id,
            Action = isPhone ? "PHONE_OTP_RESENT" : "EMAIL_OTP_RESENT",
            IpAddress = request.IpAddress,
            Metadata = $"OTP resent for user {user.Id}",
            Severity = "INFO",
            CreatedAt = DateTime.UtcNow
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("OTP resent for user {UserId} with purpose {Purpose}", user.Id, purpose);

        var currentNextStep = _activationService.GetNextOnboardingStep(user);

        return new SignupSessionResponse(
            Success: true,
            SessionToken: request.SessionToken,
            AccountStatus: user.AccountStatus,
            NextStep: currentNextStep,
            EmailVerified: user.EmailVerified,
            PhoneVerified: user.PhoneVerified,
            TermsAccepted: user.TermsAccepted,
            WalletActivated: user.WalletActivated,
            MaskedEmail: MaskEmail(user.Email),
            MaskedPhone: MaskPhone(user.Phone),
            UserId: user.Id,
            Message: "A new verification code was sent.");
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
