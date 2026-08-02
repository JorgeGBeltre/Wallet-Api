using FluentAssertions;
using Moq;
using WalletApp.Application.Auth.Commands.VerifyLogin2fa;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;

namespace WalletApp.UnitTests.Auth;

public sealed class VerifyLogin2faCommandHandlerTests
{
    private readonly Mock<IUserRepository> _userRepositoryMock = new();
    private readonly Mock<IUserSessionRepository> _sessionRepositoryMock = new();
    private readonly Mock<IArgon2Service> _argon2ServiceMock = new();
    private readonly Mock<ITokenService> _tokenServiceMock = new();
    private readonly Mock<ITotpService> _totpServiceMock = new();
    private readonly Mock<ICacheService> _cacheServiceMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();

    private VerifyLogin2faCommandHandler CreateHandler() => new(
        _userRepositoryMock.Object,
        _sessionRepositoryMock.Object,
        _argon2ServiceMock.Object,
        _tokenServiceMock.Object,
        _totpServiceMock.Object,
        _cacheServiceMock.Object,
        _unitOfWorkMock.Object);

    private User CreateTwoFactorUser() => new()
    {
        Email = "2fa-user@example.com",
        FullName = "Two Factor User",
        PasswordHash = "hash",
        PasswordSalt = new byte[16],
        IsActive = true,
        TotpEnabled = true,
        TotpSecret = "SECRETBASE32"
    };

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
    public async Task Handle_CorrectPasswordAndValidCode_IssuesTokensAndCreatesSession()
    {
        // Arrange
        SetupCommonMocks();
        var user = CreateTwoFactorUser();
        _userRepositoryMock.Setup(r => r.GetByEmailAsync(user.Email)).ReturnsAsync(user);
        _totpServiceMock.Setup(s => s.VerifyCode(user.TotpSecret!, "123456")).Returns(true);

        var command = new VerifyLogin2faCommand(user.Email, "correct-password", "123456");
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.AccessToken.Should().Be("access-token");
        result.Value.RefreshToken.Should().Be("refresh-token");
        result.Value.RequiresTwoFactor.Should().BeFalse();
        result.Value.UserId.Should().Be(user.Id);

        _sessionRepositoryMock.Verify(r => r.AddAsync(It.IsAny<UserSession>()), Times.Once);
    }

    [Fact]
    public async Task Handle_CorrectPasswordButInvalidCode_ReturnsErrorWithoutIssuingTokens()
    {
        // Arrange
        SetupCommonMocks();
        var user = CreateTwoFactorUser();
        _userRepositoryMock.Setup(r => r.GetByEmailAsync(user.Email)).ReturnsAsync(user);
        _totpServiceMock.Setup(s => s.VerifyCode(user.TotpSecret!, "000000")).Returns(false);

        var command = new VerifyLogin2faCommand(user.Email, "correct-password", "000000");
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("TwoFactor.InvalidCode");

        _sessionRepositoryMock.Verify(r => r.AddAsync(It.IsAny<UserSession>()), Times.Never);
        _tokenServiceMock.Verify(s => s.GenerateAccessToken(It.IsAny<User>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WrongPassword_ReturnsAuthErrorWithoutVerifyingCode()
    {
        // Arrange
        var user = CreateTwoFactorUser();
        _userRepositoryMock.Setup(r => r.GetByEmailAsync(user.Email)).ReturnsAsync(user);
        _argon2ServiceMock
            .Setup(s => s.VerifyPassword(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<byte[]>()))
            .Returns(false);

        var command = new VerifyLogin2faCommand(user.Email, "wrong-password", "123456");
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Auth.InvalidCredentials");

        _totpServiceMock.Verify(s => s.VerifyCode(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        _sessionRepositoryMock.Verify(r => r.AddAsync(It.IsAny<UserSession>()), Times.Never);
    }

    [Fact]
    public async Task Handle_UserNotFound_ReturnsAuthError()
    {
        // Arrange
        _userRepositoryMock.Setup(r => r.GetByEmailAsync(It.IsAny<string>())).ReturnsAsync((User?)null);

        var command = new VerifyLogin2faCommand("missing@example.com", "any-password", "123456");
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Auth.InvalidCredentials");
    }

    [Fact]
    public async Task Handle_CorrectPasswordButInvalidCode_IncrementsFailedLoginAttempts()
    {
        // Arrange
        SetupCommonMocks();
        var user = CreateTwoFactorUser();
        user.FailedLoginAttempts = 2;
        _userRepositoryMock.Setup(r => r.GetByEmailAsync(user.Email)).ReturnsAsync(user);
        _totpServiceMock.Setup(s => s.VerifyCode(user.TotpSecret!, "000000")).Returns(false);

        var command = new VerifyLogin2faCommand(user.Email, "correct-password", "000000");
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("TwoFactor.InvalidCode");
        user.FailedLoginAttempts.Should().Be(3);
        user.IsLocked.Should().BeFalse();
        _userRepositoryMock.Verify(r => r.Update(user), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_InvalidCode_AtThreshold_LocksAccount()
    {
        // Arrange
        SetupCommonMocks();
        var user = CreateTwoFactorUser();
        user.FailedLoginAttempts = 4; // one more failure should reach the threshold of 5
        _userRepositoryMock.Setup(r => r.GetByEmailAsync(user.Email)).ReturnsAsync(user);
        _totpServiceMock.Setup(s => s.VerifyCode(user.TotpSecret!, "000000")).Returns(false);

        var command = new VerifyLogin2faCommand(user.Email, "correct-password", "000000");
        var handler = CreateHandler();
        var before = DateTime.UtcNow;

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("TwoFactor.InvalidCode");
        user.FailedLoginAttempts.Should().Be(5);
        user.IsLocked.Should().BeTrue();
        user.LockedUntil.Should().NotBeNull();
        user.LockedUntil!.Value.Should().BeOnOrAfter(before.AddMinutes(15)).And.BeOnOrBefore(DateTime.UtcNow.AddMinutes(15));
    }

    [Fact]
    public async Task Handle_AccountLocked_RejectsUpFront_WithoutCheckingCode()
    {
        // Arrange
        var user = CreateTwoFactorUser();
        user.IsLocked = true;
        user.LockedUntil = DateTime.UtcNow.AddMinutes(10);
        _userRepositoryMock.Setup(r => r.GetByEmailAsync(user.Email)).ReturnsAsync(user);

        var command = new VerifyLogin2faCommand(user.Email, "correct-password", "123456");
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Auth.AccountLocked");

        _argon2ServiceMock.Verify(s => s.VerifyPassword(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<byte[]>()), Times.Never);
        _totpServiceMock.Verify(s => s.VerifyCode(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        _sessionRepositoryMock.Verify(r => r.AddAsync(It.IsAny<UserSession>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ValidCode_ResetsFailedLoginAttemptsToZero()
    {
        // Arrange
        SetupCommonMocks();
        var user = CreateTwoFactorUser();
        user.FailedLoginAttempts = 3;
        _userRepositoryMock.Setup(r => r.GetByEmailAsync(user.Email)).ReturnsAsync(user);
        _totpServiceMock.Setup(s => s.VerifyCode(user.TotpSecret!, "123456")).Returns(true);

        var command = new VerifyLogin2faCommand(user.Email, "correct-password", "123456");
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        user.FailedLoginAttempts.Should().Be(0);
        user.IsLocked.Should().BeFalse();
        user.LockedUntil.Should().BeNull();
    }
}
