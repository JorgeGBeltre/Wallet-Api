using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using WalletApp.API.Configuration;
using WalletApp.Application.Auth.Commands.CompleteSignup;
using WalletApp.Application.Auth.Commands.Login;
using WalletApp.Application.Auth.Commands.RefreshToken;
using WalletApp.Application.Auth.Commands.SignupPhone;
using WalletApp.Application.Auth.Commands.Verification;
using WalletApp.Application.Behaviors;
using WalletApp.Application.Common.Options;
using WalletApp.Application.Interfaces;
using WalletApp.Application.Services;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Interfaces;
using WalletApp.Infrastructure.External.Swapped;
using WalletApp.Infrastructure.Security.Services;
using WalletApp.Shared;
using Xunit;

namespace WalletApp.UnitTests.Security;

public sealed class SecurityAuditRegressionTests
{
    private sealed class FakeHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;
        public string ApplicationName { get; set; } = "WalletApp.UnitTests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }

    [Fact]
    public async Task SEC01_SendVerificationOtp_BlocksUnauthenticatedPhoneOverwriteOnActiveAccount()
    {
        var victim = new User
        {
            Email = "admin@walletapp.com",
            Phone = "+18095550000",
            IsActive = true,
            AccountStatus = "ACTIVE",
            EmailVerified = true,
            PhoneVerified = true
        };

        var userRepo = new Mock<IUserRepository>();
        var sessionRepo = new Mock<ISignupSessionRepository>();
        var otpService = new Mock<IOtpService>();
        var otpNotifier = new Mock<IOtpNotificationService>();
        var uow = new Mock<IUnitOfWork>();

        userRepo.Setup(r => r.GetByEmailAsync(victim.Email)).ReturnsAsync(victim);

        var handler = new SendVerificationOtpCommandHandler(
            userRepo.Object,
            sessionRepo.Object,
            otpService.Object,
            otpNotifier.Object,
            new AccountActivationService(Options.Create(new SignupOptions())),
            uow.Object,
            Mock.Of<ILogger<SendVerificationOtpCommandHandler>>());

        var result = await handler.Handle(
            new SendVerificationOtpCommand(null, victim.Email, "+19998887777", "PHONE", "203.0.113.9"),
            CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        victim.Phone.Should().Be("+18095550000");
        otpService.Verify(o => o.GenerateOtpAsync(It.IsAny<Guid>(), It.IsAny<OtpPurpose>(), It.IsAny<string?>()), Times.Never);
    }

    [Fact]
    public async Task SEC01_SignupPhone_BlocksPasswordOrTotpAccountFromPhoneOnlyReauth()
    {
        var protectedUser = new User
        {
            Email = "user@company.com",
            Phone = "+18095551111",
            PasswordHash = "argon2-user-password",
            PasswordSalt = new byte[16],
            TotpEnabled = true,
            IsActive = true,
            PhoneVerified = true,
            AccountStatus = "ACTIVE"
        };

        var userRepo = new Mock<IUserRepository>();
        var sessionRepo = new Mock<ISignupSessionRepository>();
        var otpService = new Mock<IOtpService>();
        var otpNotifier = new Mock<IOtpNotificationService>();
        var uow = new Mock<IUnitOfWork>();

        userRepo.Setup(r => r.GetByPhoneAsync(protectedUser.Phone)).ReturnsAsync(protectedUser);

        var handler = new SignupPhoneCommandHandler(
            userRepo.Object,
            sessionRepo.Object,
            Mock.Of<IArgon2Service>(),
            otpService.Object,
            otpNotifier.Object,
            new AccountActivationService(Options.Create(new SignupOptions())),
            Mock.Of<IAuditLogRepository>(),
            uow.Object,
            Mock.Of<ILogger<SignupPhoneCommandHandler>>());

        var result = await handler.Handle(
            new SignupPhoneCommand(protectedUser.Phone, null, null, "203.0.113.9"),
            CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        otpService.Verify(o => o.GenerateOtpAsync(It.IsAny<Guid>(), It.IsAny<OtpPurpose>(), It.IsAny<string?>()), Times.Never);
    }

    [Fact]
    public async Task SEC02_SwappedWebhook_WithEmptyOrPlaceholderSecret_FailsClosed()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Swapped:ApiKey"] = "",
                ["Swapped:SecretKey"] = ""
            })
            .Build();

        var sut = new SwappedService(
            config,
            new HttpClient(),
            Mock.Of<IWalletRepository>(),
            Mock.Of<ILogger<SwappedService>>());

        var payload = """{"order_id":"ord-1","order_status":"order_completed","external_customer_id":"11111111-1111-1111-1111-111111111111","order_amount_usd":5000}""";
        using var emptyKeyHmac = new HMACSHA256(Array.Empty<byte>());
        var forgedSig = Convert.ToBase64String(emptyKeyHmac.ComputeHash(Encoding.UTF8.GetBytes(payload)));

        var act = async () => await sut.ProcessWebhookAsync(payload, forgedSig);
        await act.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public async Task SEC03_LoggingPipelineBehavior_NeverLogsPlaintextPasswordOrSecrets()
    {
        var loggedMessages = new List<string>();
        var loggerMock = new Mock<ILogger<LoggingPipelineBehavior<LoginCommand, Result<WalletApp.Application.DTOs.AuthResponse>>>>();
        loggerMock
            .Setup(l => l.Log(
                It.IsAny<LogLevel>(),
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()))
            .Callback(new InvocationAction(inv =>
            {
                var state = inv.Arguments[2];
                loggedMessages.Add(state?.ToString() ?? string.Empty);
            }));

        var behavior = new LoggingPipelineBehavior<LoginCommand, Result<WalletApp.Application.DTOs.AuthResponse>>(loggerMock.Object);
        var secretPassword = "SuperSecretPassword!999";
        var cmd = new LoginCommand("alice@example.com", secretPassword, "127.0.0.1");

        await behavior.Handle(cmd, _ => Task.FromResult(Result.Failure<WalletApp.Application.DTOs.AuthResponse>(new Error("Test", "Err"))), CancellationToken.None);

        loggedMessages.Should().NotContain(m => m.Contains(secretPassword, StringComparison.Ordinal));
    }

    [Fact]
    public async Task SEC04_RefreshToken_WhenUserLockedByAdmin_BlocksTokenRotation()
    {
        var lockedUser = new User
        {
            Email = "locked@example.com",
            IsActive = true,
            IsLocked = true,
            LockedUntil = DateTime.UtcNow.AddHours(1)
        };

        var tokenService = new Mock<ITokenService>();
        var userRepo = new Mock<IUserRepository>();
        var sessionRepo = new Mock<IUserSessionRepository>();

        var claims = new[] { new Claim("sub", lockedUser.Id.ToString()) };
        tokenService.Setup(t => t.GetPrincipalFromExpiredToken("expired-jwt"))
            .Returns(new ClaimsPrincipal(new ClaimsIdentity(claims)));
        userRepo.Setup(r => r.GetByIdAsync(lockedUser.Id)).ReturnsAsync(lockedUser);

        var refreshToken = "valid-refresh-token";
        sessionRepo.Setup(s => s.FindAsync(It.IsAny<System.Linq.Expressions.Expression<Func<UserSession, bool>>>()))
            .ReturnsAsync(new List<UserSession>
            {
                new()
                {
                    UserId = lockedUser.Id,
                    RefreshTokenHash = BCrypt.Net.BCrypt.HashPassword(refreshToken),
                    IsActive = true,
                    ExpiresAt = DateTime.UtcNow.AddDays(5)
                }
            });

        var handler = new RefreshTokenCommandHandler(
            userRepo.Object,
            sessionRepo.Object,
            tokenService.Object,
            Mock.Of<ITokenBlacklist>(),
            Mock.Of<IAuditLogRepository>(),
            Mock.Of<IUnitOfWork>());

        var result = await handler.Handle(new RefreshTokenCommand("expired-jwt", refreshToken), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        tokenService.Verify(t => t.GenerateAccessToken(It.IsAny<User>()), Times.Never);
    }

    [Fact]
    public async Task SEC05_OtpService_ConcurrentReplayOfValidSingleUseOtp_SucceedsOnlyOnce()
    {
        var userId = Guid.NewGuid();
        var plainOtp = "482910";
        var storedOtp = new OtpCode
        {
            UserId = userId,
            CodeHash = BCrypt.Net.BCrypt.HashPassword(plainOtp),
            Purpose = OtpPurpose.TransactionConfirm,
            ExpiresAt = DateTime.UtcNow.AddMinutes(5),
            Attempts = 0,
            MaxAttempts = 3
        };

        var otpRepo = new Mock<IOtpCodeRepository>();
        otpRepo.Setup(r => r.GetActiveOtpAsync(userId, OtpPurpose.TransactionConfirm))
            .ReturnsAsync(() => storedOtp.UsedAt == null && storedOtp.ExpiresAt > DateTime.UtcNow ? storedOtp : null);

        var sut = new OtpService(otpRepo.Object);

        var tasks = Enumerable.Range(0, 5)
            .Select(_ => Task.Run(() => sut.VerifyOtpAsync(userId, OtpPurpose.TransactionConfirm, plainOtp)))
            .ToArray();

        var results = await Task.WhenAll(tasks);

        results.Count(r => r).Should().Be(1);
    }

    [Fact]
    public void SEC02_ProductionConfigValidator_Throws_WhenSwappedEnabledWithoutSecret()
    {
        var values = new Dictionary<string, string?>
        {
            ["Encryption:CardKey"] = "ThisIsARealNonDefaultKey1234567890!!",
            ["Security:LocalDevKek"] = "RealProductionMasterKek32BytesLong!!",
            ["Jwt:RsaPrivateKey"] = "-----BEGIN PRIVATE KEY-----\nMIIFake\n-----END PRIVATE KEY-----",
            ["Webhooks:MonCash:Secret"] = "real-moncash-secret-value",
            ["Webhooks:Kyc:Secret"] = "real-kyc-secret-value",
            ["PayPal:WebhookId"] = "WH-REAL-12345",
            ["Email:Host"] = "smtp.real-provider.com",
            ["ConnectionStrings:DefaultConnection"] = "Host=db;Database=walletapp;Username=app;Password=SomeRealSecret!",
            ["Blockchain:Solana:Network"] = "Devnet",
            ["Blockchain:Ethereum:Network"] = "Sepolia",
            ["Blockchain:Bitcoin:Network"] = "TestNet",
            ["Swapped:Enabled"] = "true",
            ["Swapped:SecretKey"] = "sk_live_your_secret_key"
        };

        var config = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var env = new FakeHostEnvironment { EnvironmentName = Environments.Production };

        var act = () => ProductionConfigValidator.Validate(config, env);
        act.Should().Throw<InvalidOperationException>().WithMessage("*Swapped*");
    }

    [Fact]
    public async Task SEC04_AdminLockUser_RevokesActiveSessions_BlacklistsTokens_AndLogsAudit()
    {
        var user = new User { Email = "suspect@example.com", IsActive = true };
        var activeSession = new UserSession { UserId = user.Id, IsActive = true };

        var userRepo = new Mock<IUserRepository>();
        var auditRepo = new Mock<IAuditLogRepository>();
        var sessionRepo = new Mock<IUserSessionRepository>();
        var blacklist = new Mock<ITokenBlacklist>();
        var uow = new Mock<IUnitOfWork>();

        userRepo.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);
        sessionRepo
            .Setup(s => s.FindAsync(It.IsAny<System.Linq.Expressions.Expression<Func<UserSession, bool>>>()))
            .ReturnsAsync(new List<UserSession> { activeSession });

        var sut = new AdminService(userRepo.Object, auditRepo.Object, uow.Object, sessionRepo.Object, blacklist.Object);

        var ok = await sut.LockUserAsync(user.Id, new WalletApp.Application.DTOs.LockUserRequest(Lock: true, LockDurationMinutes: 30));

        ok.Should().BeTrue();
        user.IsLocked.Should().BeTrue();
        activeSession.IsActive.Should().BeFalse();
        blacklist.Verify(b => b.RevokeUserTokensAsync(user.Id, It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()), Times.Once);
        auditRepo.Verify(a => a.AddAsync(It.Is<AuditLog>(l => l.UserId == user.Id && l.Action == "ADMIN_USER_LOCKED")), Times.Once);
    }
}
