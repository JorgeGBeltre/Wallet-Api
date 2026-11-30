using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.Extensions.Logging;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.AcceptTerms;

public sealed class AcceptTermsCommandHandler
    : IRequestHandler<AcceptTermsCommand, Result<SignupSessionResponse>>
{
    private readonly IUserRepository _userRepository;
    private readonly ISignupSessionRepository _signupSessionRepository;
    private readonly IAccountActivationService _activationService;
    private readonly IAuditLogRepository _auditLogRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<AcceptTermsCommandHandler> _logger;

    public AcceptTermsCommandHandler(
        IUserRepository userRepository,
        ISignupSessionRepository signupSessionRepository,
        IAccountActivationService activationService,
        IAuditLogRepository auditLogRepository,
        IUnitOfWork unitOfWork,
        ILogger<AcceptTermsCommandHandler> logger)
    {
        _userRepository = userRepository;
        _signupSessionRepository = signupSessionRepository;
        _activationService = activationService;
        _auditLogRepository = auditLogRepository;
        _unitOfWork = unitOfWork;
        _logger = logger;
    }

    public async Task<Result<SignupSessionResponse>> Handle(
        AcceptTermsCommand request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.SessionToken))
            return new Error("Auth.SessionRequired", "A valid onboarding session token is required.");

        var session = await _signupSessionRepository.GetByTokenAsync(request.SessionToken);
        if (session is null || session.IsCompleted || session.ExpiresAt <= DateTime.UtcNow)
            return new Error("Session.Expired", "Onboarding session is invalid, expired, or already completed.");

        var user = await _userRepository.GetByIdAsync(session.UserId);

        if (user == null || user.IsDeleted || string.Equals(user.AccountStatus, "DELETED", StringComparison.OrdinalIgnoreCase))
            return new Error("User.NotFound", "User or onboarding session not found.");

        if (string.Equals(user.AccountStatus, "SUSPENDED", StringComparison.OrdinalIgnoreCase))
            return new Error("Auth.AccountInactive", "Account is suspended.");

        if (user.IsLocked && (!user.LockedUntil.HasValue || user.LockedUntil.Value > DateTime.UtcNow))
            return new Error("Auth.AccountLocked", "Account is locked.");

        user.TermsAccepted = true;
        user.TermsAcceptedAt = DateTime.UtcNow;
        user.TermsVersion = request.TermsVersion;

        user.PrivacyPolicyAccepted = true;
        user.PrivacyPolicyAcceptedAt = DateTime.UtcNow;
        user.PrivacyPolicyVersion = request.PrivacyPolicyVersion;

        user.UpdatedAt = DateTime.UtcNow;
        _userRepository.Update(user);

        if (_activationService.CanActivateWallet(user))
        {
            await _activationService.EvaluateAndActivateAsync(user, cancellationToken);
        }

        var nextStep = _activationService.GetNextOnboardingStep(user);

        if (session != null)
        {
            session.Step = nextStep;
            session.IsCompleted = user.WalletActivated;
            _signupSessionRepository.Update(session);
        }

        await _auditLogRepository.AddAsync(new AuditLog
        {
            UserId = user.Id,
            Action = "TERMS_ACCEPTED",
            IpAddress = request.IpAddress,
            Metadata = $"Terms v{request.TermsVersion} and Privacy Policy v{request.PrivacyPolicyVersion} accepted by user {user.Id}",
            Severity = "INFO",
            CreatedAt = DateTime.UtcNow
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Terms accepted by user {UserId}. Next step: {NextStep}", user.Id, nextStep);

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
            Message: "Terms and conditions accepted successfully.");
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
