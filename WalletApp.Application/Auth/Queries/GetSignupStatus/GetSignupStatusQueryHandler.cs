using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Queries.GetSignupStatus;

public sealed class GetSignupStatusQueryHandler
    : IRequestHandler<GetSignupStatusQuery, Result<SignupStatusResponse>>
{
    private readonly IUserRepository _userRepository;
    private readonly ISignupSessionRepository _signupSessionRepository;
    private readonly IAccountActivationService _activationService;

    public GetSignupStatusQueryHandler(
        IUserRepository userRepository,
        ISignupSessionRepository signupSessionRepository,
        IAccountActivationService activationService)
    {
        _userRepository = userRepository;
        _signupSessionRepository = signupSessionRepository;
        _activationService = activationService;
    }

    public async Task<Result<SignupStatusResponse>> Handle(
        GetSignupStatusQuery request,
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

        // Prevent unauthenticated account/PII enumeration on active accounts without a valid session token
        if (session is null && user.IsActive)
            return new Error("User.NotFound", "User or onboarding session not found.");

        var nextStep = _activationService.GetNextOnboardingStep(user);
        bool canActivate = _activationService.CanActivateWallet(user);

        return new SignupStatusResponse(
            AccountStatus: user.AccountStatus,
            NextStep: nextStep,
            EmailVerified: user.EmailVerified,
            PhoneVerified: user.PhoneVerified,
            TermsAccepted: user.TermsAccepted,
            WalletActivated: user.WalletActivated,
            MaskedEmail: session is not null ? MaskEmail(user.Email) : null,
            MaskedPhone: session is not null ? MaskPhone(user.Phone) : null,
            CanActivateWallet: canActivate);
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
