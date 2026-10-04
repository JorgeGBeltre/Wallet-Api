using FluentAssertions;
using Moq;
using WalletApp.Application.Auth.Commands.GoogleLogin;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Interfaces;

namespace WalletApp.UnitTests.Auth;

public sealed class GoogleLoginCommandHandlerTests
{
    private readonly Mock<IGoogleTokenValidator> _googleTokenValidatorMock = new();
    private readonly Mock<IUserRepository> _userRepositoryMock = new();
    private readonly Mock<IUserSessionRepository> _sessionRepositoryMock = new();
    private readonly Mock<ITokenService> _tokenServiceMock = new();
    private readonly Mock<IWalletService> _walletServiceMock = new();
    private readonly Mock<IArgon2Service> _argon2ServiceMock = new();
    private readonly Mock<IOtpService> _otpServiceMock = new();
    private readonly Mock<IOtpNotificationService> _otpNotificationMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();

    private GoogleLoginCommandHandler CreateHandler() => new(
        _googleTokenValidatorMock.Object,
        _userRepositoryMock.Object,
        _sessionRepositoryMock.Object,
        _tokenServiceMock.Object,
        _walletServiceMock.Object,
        _argon2ServiceMock.Object,
        _otpServiceMock.Object,
        _otpNotificationMock.Object,
        _unitOfWorkMock.Object);

    private void SetupCommonMocks()
    {
        _tokenServiceMock.Setup(s => s.GenerateAccessToken(It.IsAny<User>())).Returns("access-token");
        _tokenServiceMock.Setup(s => s.GenerateRefreshToken()).Returns("refresh-token");
        _unitOfWorkMock.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        _argon2ServiceMock.Setup(s => s.HashPassword(It.IsAny<string>(), It.IsAny<byte[]>())).Returns("hashed");
        _walletServiceMock.Setup(s => s.CreateHdWalletsForUserAsync(It.IsAny<User>())).ReturnsAsync(new List<Wallet>());
        _otpServiceMock
            .Setup(s => s.GenerateOtpAsync(It.IsAny<Guid>(), It.IsAny<OtpPurpose>(), It.IsAny<string?>()))
            .ReturnsAsync("123456");
    }

    [Fact]
    public async Task Handle_ValidToken_ExistingUserByGoogleId_ReturnsSuccessWithoutCreatingNewUser()
    {
        // Arrange
        SetupCommonMocks();
        var command = new GoogleLoginCommand("valid-id-token", "1.2.3.4");
        var payload = new GoogleTokenPayload("google-sub-123", "existing@example.com", "Existing User");
        var existingUser = new User
        {
            Email = "existing@example.com",
            FullName = "Existing User",
            GoogleId = "google-sub-123",
            IsActive = true,
            KycStatus = "PENDING"
        };

        _googleTokenValidatorMock
            .Setup(v => v.ValidateAsync(command.IdToken, It.IsAny<CancellationToken>()))
            .ReturnsAsync(payload);

        _userRepositoryMock
            .Setup(r => r.GetByGoogleIdAsync(payload.Subject))
            .ReturnsAsync(existingUser);

        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.AccessToken.Should().NotBeNullOrEmpty();
        result.Value.RefreshToken.Should().NotBeNullOrEmpty();

        _userRepositoryMock.Verify(r => r.AddAsync(It.IsAny<User>()), Times.Never);
        _sessionRepositoryMock.Verify(r => r.AddAsync(It.IsAny<UserSession>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.AtLeastOnce);
        // Existing users bypass email confirmation.
        _otpServiceMock.Verify(s => s.GenerateOtpAsync(It.IsAny<Guid>(), It.IsAny<OtpPurpose>(), It.IsAny<string?>()), Times.Never);
        _otpNotificationMock.Verify(s => s.SendOtpAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<OtpPurpose>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ValidToken_NoExistingUser_CreatesInactiveUserSendsOtpAndReturnsNoTokens()
    {
        // Arrange
        SetupCommonMocks();
        var command = new GoogleLoginCommand("valid-id-token", "1.2.3.4");
        var payload = new GoogleTokenPayload("google-sub-new", "newuser@example.com", "New Google User");

        _googleTokenValidatorMock
            .Setup(v => v.ValidateAsync(command.IdToken, It.IsAny<CancellationToken>()))
            .ReturnsAsync(payload);

        _userRepositoryMock.Setup(r => r.GetByGoogleIdAsync(payload.Subject)).ReturnsAsync((User?)null);
        _userRepositoryMock.Setup(r => r.GetByEmailAsync(payload.Email)).ReturnsAsync((User?)null);

        User? createdUser = null;
        _userRepositoryMock
            .Setup(r => r.AddAsync(It.IsAny<User>()))
            .Callback<User>(u => createdUser = u)
            .Returns(Task.CompletedTask);

        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert: first-time Google users must confirm their email before getting tokens.
        result.IsSuccess.Should().BeTrue();
        result.Value.AccessToken.Should().BeNullOrEmpty();
        result.Value.RefreshToken.Should().BeNullOrEmpty();
        result.Value.Email.Should().Be(payload.Email.ToLowerInvariant());

        createdUser.Should().NotBeNull();
        createdUser!.GoogleId.Should().Be(payload.Subject);
        createdUser.Email.Should().Be(payload.Email.ToLowerInvariant());
        createdUser.IsActive.Should().BeFalse();
        createdUser.KycStatus.Should().Be("PENDING");

        _userRepositoryMock.Verify(r => r.AddAsync(It.IsAny<User>()), Times.Once);
        _walletServiceMock.Verify(s => s.CreateHdWalletsForUserAsync(It.IsAny<User>()), Times.Once);

        // An activation OTP is generated and delivered; no session/tokens are issued yet.
        _otpServiceMock.Verify(s => s.GenerateOtpAsync(It.IsAny<Guid>(), OtpPurpose.AccountActivation, It.IsAny<string?>()), Times.Once);
        _otpNotificationMock.Verify(s => s.SendOtpAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string>(), OtpPurpose.AccountActivation), Times.Once);
        _sessionRepositoryMock.Verify(r => r.AddAsync(It.IsAny<UserSession>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ValidToken_ExistingUserByEmailWithoutGoogleId_LinksGoogleIdAndReturnsTokens()
    {
        // Arrange
        SetupCommonMocks();
        var command = new GoogleLoginCommand("valid-id-token", "1.2.3.4");
        var payload = new GoogleTokenPayload("google-sub-link", "linkme@example.com", "Link Me");
        var existingUser = new User
        {
            Email = "linkme@example.com",
            FullName = "Link Me",
            GoogleId = null,
            IsActive = true,
            KycStatus = "PENDING"
        };

        _googleTokenValidatorMock
            .Setup(v => v.ValidateAsync(command.IdToken, It.IsAny<CancellationToken>()))
            .ReturnsAsync(payload);

        _userRepositoryMock.Setup(r => r.GetByGoogleIdAsync(payload.Subject)).ReturnsAsync((User?)null);
        _userRepositoryMock.Setup(r => r.GetByEmailAsync(payload.Email)).ReturnsAsync(existingUser);

        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.AccessToken.Should().NotBeNullOrEmpty();
        result.Value.RefreshToken.Should().NotBeNullOrEmpty();

        existingUser.GoogleId.Should().Be(payload.Subject);
        _userRepositoryMock.Verify(r => r.AddAsync(It.IsAny<User>()), Times.Never);
        _userRepositoryMock.Verify(r => r.Update(existingUser), Times.Once);
        _otpServiceMock.Verify(s => s.GenerateOtpAsync(It.IsAny<Guid>(), It.IsAny<OtpPurpose>(), It.IsAny<string?>()), Times.Never);
    }

    [Fact]
    public async Task Handle_InvalidToken_ReturnsFailureWithoutWritingAnything()
    {
        // Arrange
        var command = new GoogleLoginCommand("invalid-id-token", "1.2.3.4");

        _googleTokenValidatorMock
            .Setup(v => v.ValidateAsync(command.IdToken, It.IsAny<CancellationToken>()))
            .ReturnsAsync((GoogleTokenPayload?)null);

        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Auth.InvalidGoogleToken");

        _userRepositoryMock.Verify(r => r.AddAsync(It.IsAny<User>()), Times.Never);
        _userRepositoryMock.Verify(r => r.Update(It.IsAny<User>()), Times.Never);
        _sessionRepositoryMock.Verify(r => r.AddAsync(It.IsAny<UserSession>()), Times.Never);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ValidToken_UserLocked_ReturnsAccountLockedError()
    {
        // Arrange
        SetupCommonMocks();
        var command = new GoogleLoginCommand("valid-id-token", "1.2.3.4");
        var payload = new GoogleTokenPayload("google-sub-123", "locked@example.com", "Locked User");
        var lockedUser = new User
        {
            Email = "locked@example.com",
            FullName = "Locked User",
            GoogleId = "google-sub-123",
            IsActive = true,
            IsLocked = true,
            LockedUntil = DateTime.UtcNow.AddMinutes(15),
            KycStatus = "APPROVED"
        };

        _googleTokenValidatorMock
            .Setup(v => v.ValidateAsync(command.IdToken, It.IsAny<CancellationToken>()))
            .ReturnsAsync(payload);

        _userRepositoryMock
            .Setup(r => r.GetByGoogleIdAsync(payload.Subject))
            .ReturnsAsync(lockedUser);

        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Auth.AccountLocked");
        _sessionRepositoryMock.Verify(r => r.AddAsync(It.IsAny<UserSession>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ValidToken_UserInactive_ReturnsAccountInactiveError()
    {
        // Arrange
        SetupCommonMocks();
        var command = new GoogleLoginCommand("valid-id-token", "1.2.3.4");
        var payload = new GoogleTokenPayload("google-sub-123", "inactive@example.com", "Inactive User");
        var inactiveUser = new User
        {
            Email = "inactive@example.com",
            FullName = "Inactive User",
            GoogleId = "google-sub-123",
            IsActive = false,
            KycStatus = "PENDING"
        };

        _googleTokenValidatorMock
            .Setup(v => v.ValidateAsync(command.IdToken, It.IsAny<CancellationToken>()))
            .ReturnsAsync(payload);

        _userRepositoryMock
            .Setup(r => r.GetByGoogleIdAsync(payload.Subject))
            .ReturnsAsync(inactiveUser);

        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Auth.AccountInactive");
        _sessionRepositoryMock.Verify(r => r.AddAsync(It.IsAny<UserSession>()), Times.Never);
    }

    [Fact]
    public async Task Handle_ValidToken_UserTotpEnabled_ReturnsRequiresTwoFactorWithoutTokens()
    {
        // Arrange
        SetupCommonMocks();
        var command = new GoogleLoginCommand("valid-id-token", "1.2.3.4");
        var payload = new GoogleTokenPayload("google-sub-123", "totp@example.com", "Totp User");
        var totpUser = new User
        {
            Email = "totp@example.com",
            FullName = "Totp User",
            GoogleId = "google-sub-123",
            IsActive = true,
            TotpEnabled = true,
            KycStatus = "APPROVED"
        };

        _googleTokenValidatorMock
            .Setup(v => v.ValidateAsync(command.IdToken, It.IsAny<CancellationToken>()))
            .ReturnsAsync(payload);

        _userRepositoryMock
            .Setup(r => r.GetByGoogleIdAsync(payload.Subject))
            .ReturnsAsync(totpUser);

        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.RequiresTwoFactor.Should().BeTrue();
        result.Value.AccessToken.Should().BeNull();
        result.Value.RefreshToken.Should().BeNull();
        _sessionRepositoryMock.Verify(r => r.AddAsync(It.IsAny<UserSession>()), Times.Never);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }
}
