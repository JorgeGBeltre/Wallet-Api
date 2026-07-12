using FluentAssertions;
using Moq;
using WalletApp.Application.Auth.Commands.Register;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;

namespace WalletApp.UnitTests.Auth;

public sealed class RegisterUserCommandHandlerTests
{
    private readonly Mock<IUserRepository> _userRepositoryMock = new();
    private readonly Mock<IUserSessionRepository> _sessionRepositoryMock = new();
    private readonly Mock<IArgon2Service> _argon2ServiceMock = new();
    private readonly Mock<ITokenService> _tokenServiceMock = new();
    private readonly Mock<IOtpService> _otpServiceMock = new();
    private readonly Mock<IOtpNotificationService> _otpNotificationServiceMock = new();
    private readonly Mock<IWalletService> _walletServiceMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();

    private RegisterUserCommandHandler CreateHandler() => new(
        _userRepositoryMock.Object,
        _sessionRepositoryMock.Object,
        _argon2ServiceMock.Object,
        _tokenServiceMock.Object,
        _walletServiceMock.Object,
        _unitOfWorkMock.Object);

    [Fact]
    public async Task Handle_WhenEmailAlreadyExists_ReturnsFailure()
    {
        // Arrange
        var command = new RegisterUserCommand("test@example.com", "P@ssword1!", "Test User", "+18095551234");
        _userRepositoryMock
            .Setup(r => r.GetByEmailAsync(command.Email))
            .ReturnsAsync(new User { Email = command.Email });

        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("User.AlreadyExists");
    }

    [Fact]
    public async Task Handle_WhenEmailIsNew_ReturnsSuccessWithUserData()
    {
        // Arrange
        var command = new RegisterUserCommand("new@example.com", "P@ssword1!", "New User", "+18095551234");

        _userRepositoryMock
            .Setup(r => r.GetByEmailAsync(command.Email))
            .ReturnsAsync((User?)null);

        _argon2ServiceMock
            .Setup(s => s.HashPassword(It.IsAny<string>(), It.IsAny<byte[]>()))
            .Returns("hashed_password");

        _otpServiceMock
            .Setup(s => s.GenerateOtpAsync(It.IsAny<Guid>(), It.IsAny<Domain.Enums.OtpPurpose>(), It.IsAny<string?>()))
            .ReturnsAsync("123456");

        _walletServiceMock
            .Setup(s => s.CreateHdWalletsForUserAsync(It.IsAny<User>()))
            .ReturnsAsync(new List<Wallet>());

        _tokenServiceMock
            .Setup(s => s.GenerateAccessToken(It.IsAny<User>()))
            .Returns("token");

        _tokenServiceMock
            .Setup(s => s.GenerateRefreshToken())
            .Returns("refreshToken");

        _unitOfWorkMock
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Email.Should().Be(command.Email.ToLowerInvariant());
        result.Value.FullName.Should().Be(command.FullName);
    }

    [Fact]
    public async Task Handle_WhenEmailIsNew_CallsSaveChanges()
    {
        // Arrange
        var command = new RegisterUserCommand("save@example.com", "P@ssword1!", "Save User", "+18095551234");

        _userRepositoryMock.Setup(r => r.GetByEmailAsync(command.Email)).ReturnsAsync((User?)null);
        _argon2ServiceMock.Setup(s => s.HashPassword(It.IsAny<string>(), It.IsAny<byte[]>())).Returns("hash");
        _otpServiceMock.Setup(s => s.GenerateOtpAsync(It.IsAny<Guid>(), It.IsAny<Domain.Enums.OtpPurpose>(), It.IsAny<string?>())).ReturnsAsync("000000");
        _walletServiceMock.Setup(s => s.CreateHdWalletsForUserAsync(It.IsAny<User>())).ReturnsAsync(new List<Wallet>());
        _tokenServiceMock.Setup(s => s.GenerateAccessToken(It.IsAny<User>())).Returns("token");
        _tokenServiceMock.Setup(s => s.GenerateRefreshToken()).Returns("refreshToken");
        _unitOfWorkMock.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var handler = CreateHandler();

        // Act
        await handler.Handle(command, CancellationToken.None);

        // Assert
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.AtLeastOnce);
    }
}
