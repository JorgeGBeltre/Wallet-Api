using System;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using WalletApp.Application.Auth.Commands.AcceptTerms;
using WalletApp.Application.Auth.Commands.CompleteSignup;
using WalletApp.Application.Auth.Commands.Login;
using WalletApp.Application.Auth.Commands.SignupEmail;
using WalletApp.Application.Auth.Commands.SignupPhone;
using WalletApp.Application.Auth.Commands.Verification;
using WalletApp.Application.Auth.Queries.GetSignupStatus;
using WalletApp.Application.Common.Options;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Interfaces;
using WalletApp.Infrastructure.Security.Services;
using Xunit;

namespace WalletApp.UnitTests.Auth;

public sealed class SignupVerificationTests
{
    private readonly Mock<IUserRepository> _userRepositoryMock = new();
    private readonly Mock<ISignupSessionRepository> _signupSessionRepositoryMock = new();
    private readonly Mock<IUserSessionRepository> _sessionRepositoryMock = new();
    private readonly Mock<IArgon2Service> _argon2ServiceMock = new();
    private readonly Mock<IOtpService> _otpServiceMock = new();
    private readonly Mock<IOtpNotificationService> _otpNotificationMock = new();
    private readonly Mock<ITokenService> _tokenServiceMock = new();
    private readonly Mock<IWalletService> _walletServiceMock = new();
    private readonly Mock<IEmailSender> _emailSenderMock = new();
    private readonly Mock<IAuditLogRepository> _auditLogRepositoryMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();

    private readonly SignupOptions _defaultOptions = new()
    {
        RequireEmailVerification = true,
        RequirePhoneVerification = true,
        RequireTermsAcceptance = true,
        RequireKyc = false
    };

    private IAccountActivationService CreateActivationService(SignupOptions? options = null)
    {
        return new AccountActivationService(Options.Create(options ?? _defaultOptions));
    }

    [Fact]
    public async Task SignupEmail_NewUser_CreatesPendingAccountAndDoesNotCreateWalletsOrIssueTokens()
    {
        // Arrange
        _userRepositoryMock.Setup(r => r.GetByEmailAsync(It.IsAny<string>())).ReturnsAsync((User?)null);
        _argon2ServiceMock.Setup(s => s.HashPassword(It.IsAny<string>(), It.IsAny<byte[]>())).Returns("argon2-hash");
        _otpServiceMock.Setup(s => s.GenerateOtpAsync(It.IsAny<Guid>(), OtpPurpose.EmailVerification, It.IsAny<string>()))
            .ReturnsAsync("123456");
        _unitOfWorkMock.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var activationService = CreateActivationService();
        var handler = new SignupEmailCommandHandler(
            _userRepositoryMock.Object,
            _signupSessionRepositoryMock.Object,
            _argon2ServiceMock.Object,
            _otpServiceMock.Object,
            _otpNotificationMock.Object,
            activationService,
            _auditLogRepositoryMock.Object,
            _unitOfWorkMock.Object,
            Mock.Of<ILogger<SignupEmailCommandHandler>>());

        var command = new SignupEmailCommand("user@example.com", "Password123!", "John Doe", "+18095551234", "1.1.1.1");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.AccountStatus.Should().Be("PENDING_VERIFICATION");
        result.Value.NextStep.Should().Be("EmailVerification");
        result.Value.EmailVerified.Should().BeFalse();
        result.Value.WalletActivated.Should().BeFalse();
        result.Value.SessionToken.Should().NotBeNullOrEmpty();

        // Verify HD wallets were NOT created at signup
        _walletServiceMock.Verify(w => w.CreateHdWalletsForUserAsync(It.IsAny<User>()), Times.Never);
        _userRepositoryMock.Verify(r => r.AddAsync(It.Is<User>(u => !u.IsActive && !u.WalletActivated)), Times.Once);
        _otpNotificationMock.Verify(n => n.SendOtpAsync(It.IsAny<string>(), It.IsAny<string>(), "123456", OtpPurpose.EmailVerification), Times.Once);
    }

    [Fact]
    public async Task VerifyEmail_ValidOtp_SetsEmailVerifiedAndAdvancesNextStep()
    {
        // Arrange
        var user = new User
        {
            Email = "user@example.com",
            Phone = "+18095551234",
            FullName = "John Doe",
            AccountStatus = "PENDING_VERIFICATION",
            IsActive = false,
            EmailVerified = false,
            PhoneVerified = false,
            TermsAccepted = false
        };

        var session = new SignupSession
        {
            UserId = user.Id,
            SessionToken = "valid-session-token",
            Step = "EmailVerification",
            ExpiresAt = DateTime.UtcNow.AddHours(1)
        };

        _signupSessionRepositoryMock.Setup(r => r.GetByTokenAsync("valid-session-token")).ReturnsAsync(session);
        _userRepositoryMock.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);
        _otpServiceMock.Setup(s => s.VerifyOtpAsync(user.Id, OtpPurpose.EmailVerification, "123456")).ReturnsAsync(true);
        _unitOfWorkMock.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var activationService = CreateActivationService();
        var handler = new VerifyVerificationOtpCommandHandler(
            _userRepositoryMock.Object,
            _signupSessionRepositoryMock.Object,
            _otpServiceMock.Object,
            activationService,
            _auditLogRepositoryMock.Object,
            _unitOfWorkMock.Object,
            Mock.Of<ILogger<VerifyVerificationOtpCommandHandler>>());

        var command = new VerifyVerificationOtpCommand("valid-session-token", null, null, "EMAIL", "123456", "1.1.1.1");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.EmailVerified.Should().BeTrue();
        result.Value.NextStep.Should().Be("PhoneVerification");
        user.EmailVerified.Should().BeTrue();
        user.EmailVerificationMethod.Should().Be("OTP");
    }

    [Fact]
    public async Task VerifyEmail_InvalidOtp_FailsAndDoesNotVerify()
    {
        // Arrange
        var user = new User
        {
            Email = "user@example.com",
            AccountStatus = "PENDING_VERIFICATION",
            EmailVerified = false
        };

        var session = new SignupSession
        {
            UserId = user.Id,
            SessionToken = "valid-session-token",
            Step = "EmailVerification",
            ExpiresAt = DateTime.UtcNow.AddHours(1)
        };
        _signupSessionRepositoryMock.Setup(r => r.GetByTokenAsync("valid-session-token")).ReturnsAsync(session);
        _userRepositoryMock.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);
        _otpServiceMock.Setup(s => s.VerifyOtpAsync(user.Id, OtpPurpose.EmailVerification, "000000")).ReturnsAsync(false);
        _unitOfWorkMock.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var activationService = CreateActivationService();
        var handler = new VerifyVerificationOtpCommandHandler(
            _userRepositoryMock.Object,
            _signupSessionRepositoryMock.Object,
            _otpServiceMock.Object,
            activationService,
            _auditLogRepositoryMock.Object,
            _unitOfWorkMock.Object,
            Mock.Of<ILogger<VerifyVerificationOtpCommandHandler>>());

        var command = new VerifyVerificationOtpCommand("valid-session-token", user.Email, null, "EMAIL", "000000", "1.1.1.1");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Otp.Invalid");
        user.EmailVerified.Should().BeFalse();
    }

    [Fact]
    public async Task AcceptTerms_SetsTermsAndPrivacyFlagsWithVersion()
    {
        // Arrange
        var user = new User
        {
            Email = "user@example.com",
            AccountStatus = "PENDING_VERIFICATION",
            EmailVerified = true,
            PhoneVerified = true,
            TermsAccepted = false
        };

        var session = new SignupSession
        {
            UserId = user.Id,
            SessionToken = "valid-terms-token",
            Step = "TermsAcceptance",
            ExpiresAt = DateTime.UtcNow.AddHours(1)
        };
        _signupSessionRepositoryMock.Setup(r => r.GetByTokenAsync("valid-terms-token")).ReturnsAsync(session);
        _userRepositoryMock.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);
        _unitOfWorkMock.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var activationService = CreateActivationService();
        var handler = new AcceptTermsCommandHandler(
            _userRepositoryMock.Object,
            _signupSessionRepositoryMock.Object,
            activationService,
            _auditLogRepositoryMock.Object,
            _unitOfWorkMock.Object,
            Mock.Of<ILogger<AcceptTermsCommandHandler>>());

        var command = new AcceptTermsCommand("valid-terms-token", user.Email, "2.0", "2.0", "1.1.1.1");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        user.TermsAccepted.Should().BeTrue();
        user.TermsVersion.Should().Be("2.0");
        user.PrivacyPolicyAccepted.Should().BeTrue();
        user.PrivacyPolicyVersion.Should().Be("2.0");
    }

    [Fact]
    public async Task CompleteSignup_WhenAllRequirementsMet_ActivatesAccountAndGeneratesWallets()
    {
        // Arrange
        var user = new User
        {
            Email = "verified@example.com",
            FullName = "Verified User",
            AccountStatus = "PENDING_VERIFICATION",
            IsActive = false,
            EmailVerified = true,
            PhoneVerified = true,
            TermsAccepted = true,
            WalletActivated = false
        };

        var session = new SignupSession
        {
            UserId = user.Id,
            SessionToken = "valid-complete-token",
            Step = "Completed",
            ExpiresAt = DateTime.UtcNow.AddHours(1)
        };
        _signupSessionRepositoryMock.Setup(r => r.GetByTokenAsync("valid-complete-token")).ReturnsAsync(session);
        _userRepositoryMock.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);
        _tokenServiceMock.Setup(t => t.GenerateAccessToken(user)).Returns("valid-access-token");
        _tokenServiceMock.Setup(t => t.GenerateRefreshToken()).Returns("valid-refresh-token");
        _walletServiceMock.Setup(w => w.CreateHdWalletsForUserAsync(user)).ReturnsAsync(new System.Collections.Generic.List<Wallet>());
        _unitOfWorkMock.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var activationService = CreateActivationService();
        var handler = new CompleteSignupCommandHandler(
            _userRepositoryMock.Object,
            _signupSessionRepositoryMock.Object,
            _sessionRepositoryMock.Object,
            _tokenServiceMock.Object,
            _walletServiceMock.Object,
            activationService,
            _emailSenderMock.Object,
            _auditLogRepositoryMock.Object,
            _unitOfWorkMock.Object,
            Mock.Of<ILogger<CompleteSignupCommandHandler>>());

        var command = new CompleteSignupCommand("valid-complete-token", user.Email, "1.1.1.1");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.WalletActivated.Should().BeTrue();
        result.Value.AccountStatus.Should().Be("ACTIVE");
        result.Value.AccessToken.Should().Be("valid-access-token");
        result.Value.RefreshToken.Should().Be("valid-refresh-token");
        user.IsActive.Should().BeTrue();
        user.WalletActivated.Should().BeTrue();

        _walletServiceMock.Verify(w => w.CreateHdWalletsForUserAsync(user), Times.Once);
        _sessionRepositoryMock.Verify(s => s.AddAsync(It.IsAny<UserSession>()), Times.Once);
    }

    [Fact]
    public async Task CompleteSignup_WhenRequirementsMissing_ReturnsErrorAndDoesNotCreateWallets()
    {
        // Arrange (Phone is unverified)
        var user = new User
        {
            Email = "missing-phone@example.com",
            AccountStatus = "PENDING_VERIFICATION",
            IsActive = false,
            EmailVerified = true,
            PhoneVerified = false,
            TermsAccepted = true,
            WalletActivated = false
        };

        var session = new SignupSession
        {
            UserId = user.Id,
            SessionToken = "incomplete-session-token",
            Step = "PhoneVerification",
            ExpiresAt = DateTime.UtcNow.AddHours(1)
        };
        _signupSessionRepositoryMock.Setup(r => r.GetByTokenAsync("incomplete-session-token")).ReturnsAsync(session);
        _userRepositoryMock.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);

        var activationService = CreateActivationService();
        var handler = new CompleteSignupCommandHandler(
            _userRepositoryMock.Object,
            _signupSessionRepositoryMock.Object,
            _sessionRepositoryMock.Object,
            _tokenServiceMock.Object,
            _walletServiceMock.Object,
            activationService,
            _emailSenderMock.Object,
            _auditLogRepositoryMock.Object,
            _unitOfWorkMock.Object,
            Mock.Of<ILogger<CompleteSignupCommandHandler>>());

        var command = new CompleteSignupCommand("incomplete-session-token", user.Email, "1.1.1.1");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Activation.RequirementsPending");
        _walletServiceMock.Verify(w => w.CreateHdWalletsForUserAsync(It.IsAny<User>()), Times.Never);
        user.WalletActivated.Should().BeFalse();
    }

    [Fact]
    public async Task Login_PendingAccount_ReturnsOnboardingRequiredWithNextStep()
    {
        // Arrange
        var user = new User
        {
            Email = "pending@example.com",
            FullName = "Pending User",
            PasswordHash = "hashed-pwd",
            PasswordSalt = new byte[16],
            AccountStatus = "PENDING_VERIFICATION",
            IsActive = false,
            EmailVerified = true,
            PhoneVerified = false,
            TermsAccepted = false
        };

        _userRepositoryMock.Setup(r => r.GetByEmailAsync(user.Email)).ReturnsAsync(user);
        _argon2ServiceMock.Setup(s => s.VerifyPassword("mypassword", user.PasswordHash, user.PasswordSalt)).Returns(true);
        _unitOfWorkMock.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var activationService = CreateActivationService();
        var handler = new LoginCommandHandler(
            _userRepositoryMock.Object,
            _sessionRepositoryMock.Object,
            _signupSessionRepositoryMock.Object,
            activationService,
            _argon2ServiceMock.Object,
            _tokenServiceMock.Object,
            _otpServiceMock.Object,
            _otpNotificationMock.Object,
            _auditLogRepositoryMock.Object,
            _unitOfWorkMock.Object);

        var command = new LoginCommand(user.Email, "mypassword", "1.1.1.1");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.OnboardingRequired.Should().BeTrue();
        result.Value.NextStep.Should().Be("PhoneVerification");
        result.Value.AccessToken.Should().BeNull();
        result.Value.RefreshToken.Should().BeNull();
        result.Value.SignupSessionToken.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task CompleteSignup_WhenUserAlreadyActiveWithoutSessionToken_BlocksAccountTakeover()
    {
        var activeVictim = new User
        {
            Email = "victim@example.com",
            FullName = "Active Victim",
            AccountStatus = "ACTIVE",
            IsActive = true,
            EmailVerified = true,
            PhoneVerified = true,
            TermsAccepted = true,
            WalletActivated = true
        };

        _userRepositoryMock.Setup(r => r.GetByEmailAsync(activeVictim.Email)).ReturnsAsync(activeVictim);

        var activationService = CreateActivationService();
        var handler = new CompleteSignupCommandHandler(
            _userRepositoryMock.Object,
            _signupSessionRepositoryMock.Object,
            _sessionRepositoryMock.Object,
            _tokenServiceMock.Object,
            _walletServiceMock.Object,
            activationService,
            _emailSenderMock.Object,
            _auditLogRepositoryMock.Object,
            _unitOfWorkMock.Object,
            Mock.Of<ILogger<CompleteSignupCommandHandler>>());

        var result = await handler.Handle(new CompleteSignupCommand(null, activeVictim.Email, "1.2.3.4"), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Auth.AlreadyActive");
        _tokenServiceMock.Verify(t => t.GenerateAccessToken(It.IsAny<User>()), Times.Never);
    }

    [Fact]
    public async Task CompleteSignup_WhenPhoneReauthOtpStillPending_BlocksTokenIssuance()
    {
        var session = new SignupSession
        {
            UserId = Guid.NewGuid(),
            SessionToken = "pending-phone-reauth-token",
            Step = "PHONE_REAUTH_REQUIRED",
            ExpiresAt = DateTime.UtcNow.AddMinutes(30),
            IsCompleted = false
        };

        _signupSessionRepositoryMock.Setup(r => r.GetByTokenAsync(session.SessionToken)).ReturnsAsync(session);

        var activationService = CreateActivationService();
        var handler = new CompleteSignupCommandHandler(
            _userRepositoryMock.Object,
            _signupSessionRepositoryMock.Object,
            _sessionRepositoryMock.Object,
            _tokenServiceMock.Object,
            _walletServiceMock.Object,
            activationService,
            _emailSenderMock.Object,
            _auditLogRepositoryMock.Object,
            _unitOfWorkMock.Object,
            Mock.Of<ILogger<CompleteSignupCommandHandler>>());

        var result = await handler.Handle(new CompleteSignupCommand(session.SessionToken, null, "1.2.3.4"), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Auth.OtpRequired");
        _tokenServiceMock.Verify(t => t.GenerateAccessToken(It.IsAny<User>()), Times.Never);
    }
}
