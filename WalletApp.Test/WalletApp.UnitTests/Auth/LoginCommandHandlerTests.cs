using FluentAssertions;
using Moq;
using WalletApp.Application.Auth.Commands.Login;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Interfaces;

namespace WalletApp.UnitTests.Auth;

public sealed class LoginCommandHandlerTests
{
    private readonly Mock<IUserRepository> _userRepositoryMock = new();
    private readonly Mock<IUserSessionRepository> _sessionRepositoryMock = new();
    private readonly Mock<ISignupSessionRepository> _signupSessionRepositoryMock = new();
    private readonly Mock<IAccountActivationService> _activationServiceMock = new();
    private readonly Mock<IArgon2Service> _argon2ServiceMock = new();
    private readonly Mock<ITokenService> _tokenServiceMock = new();
    private readonly Mock<IOtpService> _otpServiceMock = new();
    private readonly Mock<IOtpNotificationService> _otpNotificationMock = new();
    private readonly Mock<IAuditLogRepository> _auditLogRepositoryMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();

    private LoginCommandHandler CreateHandler() => new(
        _userRepositoryMock.Object,
        _sessionRepositoryMock.Object,
        _signupSessionRepositoryMock.Object,
        _activationServiceMock.Object,
        _argon2ServiceMock.Object,
        _tokenServiceMock.Object,
        _otpServiceMock.Object,
        _otpNotificationMock.Object,
        _auditLogRepositoryMock.Object,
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
    public async Task Handle_ValidCredentials_TotpEnabled_ReturnsRequiresTwoFactorWithoutIssuingTokensOrSession()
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
            AccountStatus = "ACTIVE",
            TotpEnabled = true,
            TotpSecret = "SECRETBASE32"
        };

        _userRepositoryMock.Setup(r => r.GetByEmailAsync(user.Email)).ReturnsAsync(user);

        var command = new LoginCommand(user.Email, "correct-password", "1.2.3.4");
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.RequiresTwoFactor.Should().BeTrue();
        result.Value.AccessToken.Should().BeNullOrEmpty();
        result.Value.RefreshToken.Should().BeNullOrEmpty();
        result.Value.Email.Should().Be(user.Email);
        result.Value.UserId.Should().Be(user.Id);

        _sessionRepositoryMock.Verify(r => r.AddAsync(It.IsAny<UserSession>()), Times.Never);
        _tokenServiceMock.Verify(s => s.GenerateAccessToken(It.IsAny<User>()), Times.Never);
        _tokenServiceMock.Verify(s => s.GenerateRefreshToken(), Times.Never);
    }

    [Fact]
    public async Task Handle_ValidCredentials_TotpDisabled_ReturnsTokensAndCreatesSession()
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
            AccountStatus = "ACTIVE",
            TotpEnabled = false
        };

        _userRepositoryMock.Setup(r => r.GetByEmailAsync(user.Email)).ReturnsAsync(user);

        var command = new LoginCommand(user.Email, "correct-password", "1.2.3.4");
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.RequiresTwoFactor.Should().BeFalse();
        result.Value.AccessToken.Should().Be("access-token");
        result.Value.RefreshToken.Should().Be("refresh-token");

        _sessionRepositoryMock.Verify(r => r.AddAsync(It.IsAny<UserSession>()), Times.Once);
    }

    [Fact]
    public async Task Handle_InvalidPassword_ReturnsAuthErrorWithoutTokens()
    {
        // Arrange
        var user = new User
        {
            Email = "user@example.com",
            PasswordHash = "hash",
            PasswordSalt = new byte[16],
            IsActive = true
        };

        _userRepositoryMock.Setup(r => r.GetByEmailAsync(user.Email)).ReturnsAsync(user);
        _argon2ServiceMock
            .Setup(s => s.VerifyPassword(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<byte[]>()))
            .Returns(false);
        _unitOfWorkMock.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var command = new LoginCommand(user.Email, "wrong-password", "1.2.3.4");
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Auth.InvalidCredentials");
        _sessionRepositoryMock.Verify(r => r.AddAsync(It.IsAny<UserSession>()), Times.Never);
    }
}
