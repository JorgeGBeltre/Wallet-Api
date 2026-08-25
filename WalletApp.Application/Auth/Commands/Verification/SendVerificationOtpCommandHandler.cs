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

public sealed class SendVerificationOtpCommandHandler
    : IRequestHandler<SendVerificationOtpCommand, Result<SignupSessionResponse>>
{
    private readonly IUserRepository _userRepository;
    private readonly ISignupSessionRepository _signupSessionRepository;
    private readonly IOtpService _otpService;
    private readonly IOtpNotificationService _otpNotificationService;
    private readonly IAccountActivationService _activationService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<SendVerificationOtpCommandHandler> _logger;

    public SendVerificationOtpCommandHandler(
        IUserRepository userRepository,
        ISignupSessionRepository signupSessionRepository,
        IOtpService otpService,
        IOtpNotificationService otpNotificationService,
        IAccountActivationService activationService,
        IUnitOfWork unitOfWork,
        ILogger<SendVerificationOtpCommandHandler> logger)
    {
        _userRepository = userRepository;
        _signupSessionRepository = signupSessionRepository;
        _otpService = otpService;
        _otpNotificationService = otpNotificationService;
        _activationService = activationService;
        _unitOfWork = unitOfWork;
        _logger = logger;
    }

    public async Task<Result<SignupSessionResponse>> Handle(
        SendVerificationOtpCommand request,
        CancellationToken cancellationToken)
    {
        User? user = null;

        if (!string.IsNullOrWhiteSpace(request.SessionToken))
        {
            var session = await _signupSessionRepository.GetByTokenAsync(request.SessionToken);
            if (session != null)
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

        if (user == null)
            return new Error("User.NotFound", "User or onboarding session not found.");

        var isPhone = string.Equals(request.Purpose, "PHONE", StringComparison.OrdinalIgnoreCase);
        var purpose = isPhone ? OtpPurpose.PhoneVerification : OtpPurpose.EmailVerification;

        if (isPhone && !string.IsNullOrWhiteSpace(request.Phone) && user.Phone != request.Phone.Trim())
        {
            user.Phone = request.Phone.Trim();
            _userRepository.Update(user);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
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

        var nextStep = _activationService.GetNextOnboardingStep(user);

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
            Message: $"Verification code sent to {(isPhone ? "phone" : "email")}.");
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
