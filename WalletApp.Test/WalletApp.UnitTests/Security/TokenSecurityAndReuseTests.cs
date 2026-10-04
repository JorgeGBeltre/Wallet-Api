using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Caching.Memory;
using Moq;
using WalletApp.Application.Auth.Commands.RefreshToken;
using WalletApp.Application.Auth.Commands.ResetPassword;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Interfaces;
using WalletApp.Infrastructure.Redis;
using Xunit;

namespace WalletApp.UnitTests.Security;

public sealed class TokenSecurityAndReuseTests
{
    [Fact]
    public async Task RefreshToken_WhenReused_DetectsBreach_RevokesAllSessions_AndLogsCriticalAudit()
    {
        // Arrange
        var user = new User { Email = "compromised@example.com", FullName = "Compromised User" };
        var userId = user.Id;

        var tokenServiceMock = new Mock<ITokenService>();
        var userRepoMock = new Mock<IUserRepository>();
        var sessionRepoMock = new Mock<IUserSessionRepository>();
        var blacklistMock = new Mock<ITokenBlacklist>();
        var auditMock = new Mock<IAuditLogRepository>();
        var uowMock = new Mock<IUnitOfWork>();

        var expiredAccessToken = "expired.jwt.token";
        var reusedRefreshToken = "stolen-refresh-token-xyz";
        var reusedHash = BCrypt.Net.BCrypt.HashPassword(reusedRefreshToken);

        var claims = new List<Claim> { new Claim("sub", userId.ToString()) };
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims));

        tokenServiceMock.Setup(t => t.GetPrincipalFromExpiredToken(expiredAccessToken)).Returns(principal);
        userRepoMock.Setup(u => u.GetByIdAsync(userId)).ReturnsAsync(user);

        // Inactive session that matches the stolen/reused refresh token
        var inactiveSession = new UserSession
        {
            UserId = userId,
            RefreshTokenHash = reusedHash,
            IsActive = false
        };

        // Active sessions currently open on victim's devices
        var activeSession1 = new UserSession { UserId = userId, RefreshTokenHash = BCrypt.Net.BCrypt.HashPassword("token1"), IsActive = true };
        var activeSession2 = new UserSession { UserId = userId, RefreshTokenHash = BCrypt.Net.BCrypt.HashPassword("token2"), IsActive = true };

        // 1st call: search active sessions (none match reused token) -> returns empty
        // 2nd call: search inactive sessions -> returns inactiveSession (matches reused token!)
        // 3rd call: search active sessions to revoke -> returns activeSession1 & activeSession2
        sessionRepoMock
            .SetupSequence(s => s.FindAsync(It.IsAny<Expression<Func<UserSession, bool>>>()))
            .ReturnsAsync(new List<UserSession>())
            .ReturnsAsync(new List<UserSession> { inactiveSession })
            .ReturnsAsync(new List<UserSession> { activeSession1, activeSession2 });

        var handler = new RefreshTokenCommandHandler(
            userRepoMock.Object,
            sessionRepoMock.Object,
            tokenServiceMock.Object,
            blacklistMock.Object,
            auditMock.Object,
            uowMock.Object);

        // Act
        var result = await handler.Handle(new RefreshTokenCommand(expiredAccessToken, reusedRefreshToken), CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.Error.Code.Should().Be("Token.ReuseDetected");

        // Verify all active sessions were revoked
        activeSession1.IsActive.Should().BeFalse();
        activeSession2.IsActive.Should().BeFalse();
        sessionRepoMock.Verify(s => s.Update(activeSession1), Times.Once);
        sessionRepoMock.Verify(s => s.Update(activeSession2), Times.Once);

        // Verify user-level token revocation was triggered
        blacklistMock.Verify(b => b.RevokeUserTokensAsync(userId, It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()), Times.Once);

        // Verify CRITICAL audit log was created
        auditMock.Verify(a => a.AddAsync(It.Is<AuditLog>(l =>
            l.UserId == userId &&
            l.Action == "REFRESH_TOKEN_REUSE_DETECTED" &&
            l.Severity == "CRITICAL")), Times.Once);

        uowMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ResetPassword_RevokesActiveSessions_AndRevokesTokens()
    {
        // Arrange
        var user = new User
        {
            Email = "reset@example.com",
            FullName = "Reset User",
            PasswordHash = "old-hash",
            PasswordSalt = new byte[16]
        };
        var userId = user.Id;

        var userRepoMock = new Mock<IUserRepository>();
        var sessionRepoMock = new Mock<IUserSessionRepository>();
        var otpServiceMock = new Mock<IOtpService>();
        var argon2Mock = new Mock<IArgon2Service>();
        var blacklistMock = new Mock<ITokenBlacklist>();
        var auditMock = new Mock<IAuditLogRepository>();
        var uowMock = new Mock<IUnitOfWork>();

        userRepoMock.Setup(r => r.GetByEmailAsync(user.Email)).ReturnsAsync(user);
        otpServiceMock.Setup(o => o.VerifyOtpAsync(user.Id, OtpPurpose.PasswordReset, "123456")).ReturnsAsync(true);
        argon2Mock.Setup(a => a.HashPassword("NewPassword123!", It.IsAny<byte[]>())).Returns("new-hash");

        var activeSession = new UserSession { UserId = user.Id, IsActive = true };
        sessionRepoMock
            .Setup(r => r.FindAsync(It.IsAny<Expression<Func<UserSession, bool>>>()))
            .ReturnsAsync(new List<UserSession> { activeSession });

        var handler = new ResetPasswordCommandHandler(
            userRepoMock.Object,
            sessionRepoMock.Object,
            otpServiceMock.Object,
            argon2Mock.Object,
            blacklistMock.Object,
            auditMock.Object,
            uowMock.Object);

        // Act
        var result = await handler.Handle(new ResetPasswordCommand(user.Email, "123456", "NewPassword123!"), CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        activeSession.IsActive.Should().BeFalse();
        sessionRepoMock.Verify(r => r.Update(activeSession), Times.Once);
        blacklistMock.Verify(b => b.RevokeUserTokensAsync(user.Id, It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()), Times.Once);
        auditMock.Verify(a => a.AddAsync(It.Is<AuditLog>(l => l.UserId == user.Id && l.Action == "PASSWORD_RESET_COMPLETED")), Times.Once);
    }

    [Fact]
    public async Task ResetPassword_WhenUserNotFound_ReturnsGenericOtpInvalidError()
    {
        // Anti-enumeration test: unknown user must return generic Otp.Invalid instead of User.NotFound
        var userRepoMock = new Mock<IUserRepository>();
        var sessionRepoMock = new Mock<IUserSessionRepository>();
        var otpServiceMock = new Mock<IOtpService>();
        var argon2Mock = new Mock<IArgon2Service>();
        var blacklistMock = new Mock<ITokenBlacklist>();
        var auditMock = new Mock<IAuditLogRepository>();
        var uowMock = new Mock<IUnitOfWork>();

        userRepoMock.Setup(r => r.GetByEmailAsync("nonexistent@example.com")).ReturnsAsync((User?)null);

        var handler = new ResetPasswordCommandHandler(
            userRepoMock.Object,
            sessionRepoMock.Object,
            otpServiceMock.Object,
            argon2Mock.Object,
            blacklistMock.Object,
            auditMock.Object,
            uowMock.Object);

        var result = await handler.Handle(new ResetPasswordCommand("nonexistent@example.com", "123456", "NewPassword123!"), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Otp.Invalid");
    }

    [Fact]
    public async Task StolenTokenSimulation_AfterUserRevocation_IsUserRevokedAsync_RejectsStolenToken()
    {
        // Section 36 of specification:
        // User obtains token at T0 -> Attacker steals token -> User revokes at T1 -> Token at T0 must be rejected
        var cache = new MemoryCache(new MemoryCacheOptions());
        var blacklist = new InMemoryTokenBlacklist(cache);

        var userId = Guid.NewGuid();
        var issuedAtT0 = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        // Initially token is valid
        (await blacklist.IsUserRevokedAsync(userId, issuedAtT0)).Should().BeFalse();

        // User changes password / logs out / revokes sessions at T1
        await Task.Delay(50); // slight time shift
        await blacklist.RevokeUserTokensAsync(userId, TimeSpan.FromMinutes(15));

        // Attacker attempts to use stolen token issued at T0: MUST BE REJECTED
        (await blacklist.IsUserRevokedAsync(userId, issuedAtT0)).Should().BeTrue();

        // A new token issued after T1 (e.g. after re-authenticating) should be accepted
        var newIssuedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 10;
        (await blacklist.IsUserRevokedAsync(userId, newIssuedAt)).Should().BeFalse();
    }
}
