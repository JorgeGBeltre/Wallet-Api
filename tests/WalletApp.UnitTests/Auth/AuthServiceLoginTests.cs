using FluentAssertions;
using Moq;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Application.Services;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;

namespace WalletApp.UnitTests.Auth;

/// <summary>
/// Covers the legacy AuthService.LoginAsync path, which must stay consistent with
/// LoginCommandHandler's 2FA gate: a TOTP-enabled account must never receive tokens
/// or a session directly from a password-only login.
/// </summary>
public sealed class AuthServiceLoginTests
{
    private readonly Mock<IUserRepository> _userRepositoryMock = new();
    private readonly Mock<IUserSessionRepository> _sessionRepositoryMock = new();
    private readonly Mock<IArgon2Service> _argon2ServiceMock = new();
    private readonly Mock<IOtpService> _otpServiceMock = new();
    private readonly Mock<IOtpNotificationService> _otpNotificationMock = new();
    private readonly Mock<ITokenService> _tokenServiceMock = new();
    private readonly Mock<IWalletService> _walletServiceMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();

    private AuthService CreateService() => new(
        _userRepositoryMock.Object,
        _sessionRepositoryMock.Object,
        _argon2ServiceMock.Object,
        _otpServiceMock.Object,
        _otpNotificationMock.Object,
        _tokenServiceMock.Object,
        _walletServiceMock.Object,
        _unitOfWorkMock.Object);

    private void SetupCommonMocks()
    {
        _tokenServiceMock.Setup(s => s.GenerateAccessToken(It.IsAny<User>())).Returns("access-token");
        _tokenServiceMock.Setup(s => s.GenerateRefreshToken()).Returns("refresh-token");
        _unitOfWorkMock.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        _argon2ServiceMock
            .Setup(s => s.VerifyPassword(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<byte[]>()))
            .Returns(true);
    }

    [Fact]
    public async Task LoginAsync_TotpEnabled_ReturnsRequiresTwoFactorWithoutIssuingTokensOrSession()
    {
        // Arrange
        SetupCommonMocks();
        var user = new User
        {
            Email = "2fa-user@example.com",
            FullName = "Two Factor User",
            PasswordHash = "hash",
            PasswordSalt = new byte[16],
            IsActive = true,
            TotpEnabled = true,
            TotpSecret = "SECRETBASE32"
        };
        _userRepositoryMock.Setup(r => r.GetByEmailAsync(user.Email)).ReturnsAsync(user);

        var request = new LoginRequest(user.Email, "correct-password");

        // Act
        var result = await CreateService().LoginAsync(request, "1.2.3.4");

        // Assert
        result.Success.Should().BeTrue();
        result.RequiresTwoFactor.Should().BeTrue();
        result.AccessToken.Should().BeNullOrEmpty();
        result.RefreshToken.Should().BeNullOrEmpty();
        result.Email.Should().Be(user.Email);

        _sessionRepositoryMock.Verify(r => r.AddAsync(It.IsAny<UserSession>()), Times.Never);
        _tokenServiceMock.Verify(s => s.GenerateAccessToken(It.IsAny<User>()), Times.Never);
        _tokenServiceMock.Verify(s => s.GenerateRefreshToken(), Times.Never);
    }

    [Fact]
    public async Task LoginAsync_TotpDisabled_ReturnsTokensAndCreatesSession()
    {
        // Arrange
        SetupCommonMocks();
        var user = new User
        {
            Email = "regular-user@example.com",
            FullName = "Regular User",
            PasswordHash = "hash",
            PasswordSalt = new byte[16],
            IsActive = true,
            TotpEnabled = false
        };
        _userRepositoryMock.Setup(r => r.GetByEmailAsync(user.Email)).ReturnsAsync(user);

        var request = new LoginRequest(user.Email, "correct-password");

        // Act
        var result = await CreateService().LoginAsync(request, "1.2.3.4");

        // Assert
        result.Success.Should().BeTrue();
        result.RequiresTwoFactor.Should().BeFalse();
        result.AccessToken.Should().Be("access-token");
        result.RefreshToken.Should().Be("refresh-token");

        _sessionRepositoryMock.Verify(r => r.AddAsync(It.IsAny<UserSession>()), Times.Once);
    }
}
