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

namespace WalletApp.Application.Auth.Commands.CompleteSignup;

public sealed class CompleteSignupCommandHandler
    : IRequestHandler<CompleteSignupCommand, Result<AuthResponse>>
{
    private readonly IUserRepository _userRepository;
    private readonly ISignupSessionRepository _signupSessionRepository;
    private readonly IUserSessionRepository _sessionRepository;
    private readonly ITokenService _tokenService;
    private readonly IWalletService _walletService;
    private readonly IAccountActivationService _activationService;
    private readonly IEmailSender _emailSender;
    private readonly IAuditLogRepository _auditLogRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<CompleteSignupCommandHandler> _logger;

    public CompleteSignupCommandHandler(
        IUserRepository userRepository,
        ISignupSessionRepository signupSessionRepository,
        IUserSessionRepository sessionRepository,
        ITokenService tokenService,
        IWalletService walletService,
        IAccountActivationService activationService,
        IEmailSender emailSender,
        IAuditLogRepository auditLogRepository,
        IUnitOfWork unitOfWork,
        ILogger<CompleteSignupCommandHandler> logger)
    {
        _userRepository = userRepository;
        _signupSessionRepository = signupSessionRepository;
        _sessionRepository = sessionRepository;
        _tokenService = tokenService;
        _walletService = walletService;
        _activationService = activationService;
        _emailSender = emailSender;
        _auditLogRepository = auditLogRepository;
        _unitOfWork = unitOfWork;
        _logger = logger;
    }

    public async Task<Result<AuthResponse>> Handle(
        CompleteSignupCommand request,
        CancellationToken cancellationToken)
    {
        User? user = null;
        SignupSession? session = null;

        if (string.IsNullOrWhiteSpace(request.SessionToken))
        {
            if (!string.IsNullOrWhiteSpace(request.Email))
            {
                var existingByEmail = await _userRepository.GetByEmailAsync(request.Email.Trim().ToLowerInvariant());
                if (existingByEmail is not null && existingByEmail.IsActive)
                {
                    return new Error("Auth.AlreadyActive", "Account is already active. Please sign in with your credentials.");
                }
            }

            return new Error("Auth.SessionRequired", "A valid onboarding session token is required.");
        }

        session = await _signupSessionRepository.GetByTokenAsync(request.SessionToken);
        if (session is null || session.IsCompleted || session.ExpiresAt <= DateTime.UtcNow)
        {
            return new Error("Session.Expired", "Onboarding session is invalid, expired, or already completed.");
        }

        if (string.Equals(session.Step, "PHONE_REAUTH_REQUIRED", StringComparison.Ordinal))
        {
            return new Error("Auth.OtpRequired", "Phone verification code must be confirmed before completing sign-in.");
        }

        user = await _userRepository.GetByIdAsync(session.UserId);

        if (user == null || user.IsDeleted || string.Equals(user.AccountStatus, "DELETED", StringComparison.OrdinalIgnoreCase))
            return new Error("User.NotFound", "User or onboarding session not found.");

        if (string.Equals(user.AccountStatus, "SUSPENDED", StringComparison.OrdinalIgnoreCase))
            return new Error("Auth.AccountInactive", "Account is suspended.");

        if (user.IsLocked && (!user.LockedUntil.HasValue || user.LockedUntil.Value > DateTime.UtcNow))
            return new Error("Auth.AccountLocked", user.LockedUntil.HasValue
                ? $"Account is locked until {user.LockedUntil.Value:u}."
                : "Account is locked by an administrator.");

        if (user.IsActive)
        {
            bool isPhoneAccount = (string.IsNullOrWhiteSpace(user.PasswordHash)
                                   || user.Email.EndsWith("@walletapp.internal", StringComparison.OrdinalIgnoreCase))
                                  && string.IsNullOrWhiteSpace(user.GoogleId);

            if (user.TotpEnabled || !user.PhoneVerified || !isPhoneAccount)
            {
                return new Error("Auth.UsePrimarySignIn", "This account requires password or two-factor authentication.");
            }
        }

        if (!_activationService.CanActivateWallet(user))
        {
            var nextStep = _activationService.GetNextOnboardingStep(user);
            return new Error("Activation.RequirementsPending",
                $"Cannot activate wallet. Next required step is: {nextStep}");
        }

        bool isFirstActivation = !user.WalletActivated;

        // Activate user and wallet
        user.AccountStatus = "ACTIVE";
        user.IsActive = true;
        user.WalletActivated = true;
        user.WalletActivatedAt ??= DateTime.UtcNow;
        user.UpdatedAt = DateTime.UtcNow;

        _userRepository.Update(user);

        // Generate HD Wallets only when the user does not have wallets yet
        if (user.Wallets is null || user.Wallets.Count == 0)
        {
            await _walletService.CreateHdWalletsForUserAsync(user);
        }

        if (session != null)
        {
            session.Step = "COMPLETED";
            session.IsCompleted = true;
            _signupSessionRepository.Update(session);
        }

        var accessToken = _tokenService.GenerateAccessToken(user);
        var refreshToken = _tokenService.GenerateRefreshToken();
        var refreshHash = BCrypt.Net.BCrypt.HashPassword(refreshToken);

        var userSession = new UserSession
        {
            UserId = user.Id,
            RefreshTokenHash = refreshHash,
            IpAddress = request.IpAddress ?? "127.0.0.1",
            ExpiresAt = DateTime.UtcNow.AddDays(7)
        };

        await _sessionRepository.AddAsync(userSession);

        await _auditLogRepository.AddAsync(new AuditLog
        {
            UserId = user.Id,
            Action = isFirstActivation ? "WALLET_ACTIVATED" : "PHONE_LOGIN_COMPLETED",
            IpAddress = request.IpAddress,
            Metadata = isFirstActivation
                ? $"Wallet activated and HD wallets created for user {user.Id}"
                : $"Phone sign-in completed for user {user.Id}",
            Severity = "INFO",
            CreatedAt = DateTime.UtcNow
        });

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        // Deliver welcome email on first activation if email is verified and not internal placeholder
        if (isFirstActivation && user.EmailVerified && !user.Email.EndsWith("@walletapp.internal", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var safeName = System.Net.WebUtility.HtmlEncode(user.FullName);
                await _emailSender.SendAsync(
                    user.Email,
                    "Welcome to Wallet App - Your Wallet is Ready!",
                    $"<h1>Welcome, {safeName}!</h1><p>Your wallet has been activated and is ready to use.</p>");
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to send welcome email to {Email}", user.Email);
            }
        }

        _logger.LogInformation("Account/Wallet session completed successfully for user {UserId}", user.Id);

        return new AuthResponse(
            Success: true,
            AccessToken: accessToken,
            RefreshToken: refreshToken,
            Email: user.Email,
            FullName: user.FullName,
            ErrorMessage: null,
            UserId: user.Id,
            KycStatus: user.KycStatus,
            AccountStatus: user.AccountStatus,
            OnboardingRequired: false,
            NextStep: null,
            EmailVerified: user.EmailVerified,
            PhoneVerified: user.PhoneVerified,
            TermsAccepted: user.TermsAccepted,
            WalletActivated: true,
            SignupSessionToken: null);
    }
}
