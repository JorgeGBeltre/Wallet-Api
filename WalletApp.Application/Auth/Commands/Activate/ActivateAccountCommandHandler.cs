using System;
using System.Linq;
using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Auth.Commands.Activate;

internal sealed class ActivateAccountCommandHandler : IRequestHandler<ActivateAccountCommand, Result<AuthResponse>>
{
    private readonly IUserRepository _userRepository;
    private readonly IUserSessionRepository _sessionRepository;
    private readonly IOtpService _otpService;
    private readonly ITokenService _tokenService;
    private readonly IWalletService _walletService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ISignupSessionRepository? _signupSessionRepository;

    public ActivateAccountCommandHandler(
        IUserRepository userRepository,
        IUserSessionRepository sessionRepository,
        IOtpService otpService,
        ITokenService tokenService,
        IWalletService walletService,
        IUnitOfWork unitOfWork,
        ISignupSessionRepository? signupSessionRepository = null)
    {
        _userRepository = userRepository;
        _sessionRepository = sessionRepository;
        _otpService = otpService;
        _tokenService = tokenService;
        _walletService = walletService;
        _unitOfWork = unitOfWork;
        _signupSessionRepository = signupSessionRepository;
    }

    public async Task<Result<AuthResponse>> Handle(ActivateAccountCommand request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByEmailAsync(request.Email.Trim().ToLowerInvariant());
        if (user is null || user.IsDeleted || user.AccountStatus is "DELETED" or "SUSPENDED")
            return new Error("User.NotFound", "User not found.");

        if (user.IsLocked && (!user.LockedUntil.HasValue || user.LockedUntil.Value > DateTime.UtcNow))
            return new Error("Auth.AccountLocked", user.LockedUntil.HasValue
                ? $"Account is locked until {user.LockedUntil.Value:u}."
                : "Account is locked.");

        if (user.IsActive && user.WalletActivated)
            return new Error("User.AlreadyActive", "Account is already active.");

        bool isValid = await _otpService.VerifyOtpAsync(user.Id, OtpPurpose.AccountActivation, request.Code)
                       || await _otpService.VerifyOtpAsync(user.Id, OtpPurpose.EmailVerification, request.Code);
        if (!isValid)
            return new Error("Otp.Invalid", "Invalid or expired activation OTP.");

        if (!user.PhoneVerified)
            user.Phone = string.Empty;

        user.EmailVerified = true;
        user.EmailVerifiedAt = DateTime.UtcNow;
        user.EmailVerificationMethod = "OTP";
        user.TermsAccepted = true;
        user.TermsAcceptedAt = DateTime.UtcNow;
        user.TermsVersion = "1.0";
        user.PrivacyPolicyAccepted = true;
        user.PrivacyPolicyAcceptedAt = DateTime.UtcNow;
        user.PrivacyPolicyVersion = "1.0";
        user.AccountStatus = "ACTIVE";
        user.IsActive = true;
        user.WalletActivated = true;
        user.WalletActivatedAt = DateTime.UtcNow;
        user.UpdatedAt = DateTime.UtcNow;

        _userRepository.Update(user);

        if (_signupSessionRepository is not null)
        {
            var pendingSession = await _signupSessionRepository.GetActiveByUserIdAsync(user.Id);
            if (pendingSession is not null)
            {
                pendingSession.IsCompleted = true;
                pendingSession.UpdatedAt = DateTime.UtcNow;
                pendingSession.Step = "COMPLETED";
                _signupSessionRepository.Update(pendingSession);
            }
        }

        if (!user.Wallets.Any())
        {
            await _walletService.CreateHdWalletsForUserAsync(user);
        }

        var accessToken = _tokenService.GenerateAccessToken(user);
        var refreshToken = _tokenService.GenerateRefreshToken();
        var refreshHash = BCrypt.Net.BCrypt.HashPassword(refreshToken);

        var session = new UserSession
        {
            UserId = user.Id,
            RefreshTokenHash = refreshHash,
            ExpiresAt = DateTime.UtcNow.AddDays(7)
        };

        await _sessionRepository.AddAsync(session);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new AuthResponse(
            Success: true,
            AccessToken: accessToken,
            RefreshToken: refreshToken,
            Email: user.Email,
            FullName: user.FullName,
            ErrorMessage: null,
            UserId: user.Id,
            KycStatus: user.KycStatus,
            RequiresTwoFactor: false,
            AccountStatus: user.AccountStatus,
            OnboardingRequired: false,
            NextStep: null,
            EmailVerified: user.EmailVerified,
            PhoneVerified: user.PhoneVerified,
            TermsAccepted: user.TermsAccepted,
            WalletActivated: user.WalletActivated);
    }
}
