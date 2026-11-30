using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using WalletApp.Application.Wallets.Commands.ExportMnemonic;
using WalletApp.Application.Wallets.Commands.RequestMnemonicOtp;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Interfaces;

namespace WalletApp.UnitTests.Wallets;

public sealed class ExportMnemonicCommandHandlerTests
{
    private readonly Mock<IUserRepository> _userRepositoryMock = new();
    private readonly Mock<IArgon2Service> _argon2ServiceMock = new();
    private readonly Mock<IOtpService> _otpServiceMock = new();
    private readonly Mock<IKeyVaultService> _keyVaultServiceMock = new();
    private readonly Mock<ILogger<ExportMnemonicCommand>> _loggerMock = new();

    private ExportMnemonicCommandHandler CreateHandler() => new(
        _userRepositoryMock.Object,
        _argon2ServiceMock.Object,
        _otpServiceMock.Object,
        _keyVaultServiceMock.Object,
        _loggerMock.Object);

    private static User CreateUser(string? encryptedMnemonic = "encrypted-blob") => new()
    {
        Email = "user@example.com",
        FullName = "Test User",
        PasswordHash = "hash",
        PasswordSalt = new byte[16],
        IsActive = true,
        EncryptedMnemonic = encryptedMnemonic
    };

    private const string RealMnemonic = "glove carbon trust future census census census census census census census census";

    [Fact]
    public async Task Handle_CorrectPasswordAndValidOtp_ReturnsDecryptedMnemonic()
    {
        // Arrange
        var user = CreateUser();
        _userRepositoryMock.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);
        _argon2ServiceMock
            .Setup(s => s.VerifyPassword("correct-password", user.PasswordHash, user.PasswordSalt))
            .Returns(true);
        _otpServiceMock
            .Setup(s => s.VerifyOtpAsync(user.Id, OtpPurpose.MnemonicExport, "123456"))
            .ReturnsAsync(true);
        _keyVaultServiceMock
            .Setup(s => s.DecryptPrivateKeyAsync(user.EncryptedMnemonic!))
            .ReturnsAsync(Encoding.UTF8.GetBytes(RealMnemonic));

        var command = new ExportMnemonicCommand(user.Id, "correct-password", "123456");
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Mnemonic.Should().Be(RealMnemonic);
        _keyVaultServiceMock.Verify(s => s.DecryptPrivateKeyAsync(user.EncryptedMnemonic!), Times.Once);
    }

    [Fact]
    public async Task Handle_WrongPassword_ReturnsErrorAndNeverDecrypts()
    {
        // Arrange
        var user = CreateUser();
        _userRepositoryMock.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);
        _argon2ServiceMock
            .Setup(s => s.VerifyPassword(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<byte[]>()))
            .Returns(false);

        var command = new ExportMnemonicCommand(user.Id, "wrong-password", "123456");
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Auth.InvalidCredentials");

        _otpServiceMock.Verify(
            s => s.VerifyOtpAsync(It.IsAny<Guid>(), It.IsAny<OtpPurpose>(), It.IsAny<string>()), Times.Never);
        _keyVaultServiceMock.Verify(s => s.DecryptPrivateKeyAsync(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WrongOrExpiredOtp_ReturnsErrorAndNeverDecrypts()
    {
        // Arrange
        var user = CreateUser();
        _userRepositoryMock.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);
        _argon2ServiceMock
            .Setup(s => s.VerifyPassword(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<byte[]>()))
            .Returns(true);
        _otpServiceMock
            .Setup(s => s.VerifyOtpAsync(user.Id, OtpPurpose.MnemonicExport, It.IsAny<string>()))
            .ReturnsAsync(false);

        var command = new ExportMnemonicCommand(user.Id, "correct-password", "000000");
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Auth.InvalidCredentials");
        _keyVaultServiceMock.Verify(s => s.DecryptPrivateKeyAsync(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Handle_NullEncryptedMnemonic_ReturnsNotAvailableError()
    {
        // Arrange
        var user = CreateUser(encryptedMnemonic: null);
        _userRepositoryMock.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);
        _argon2ServiceMock
            .Setup(s => s.VerifyPassword(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<byte[]>()))
            .Returns(true);
        _otpServiceMock
            .Setup(s => s.VerifyOtpAsync(user.Id, OtpPurpose.MnemonicExport, It.IsAny<string>()))
            .ReturnsAsync(true);

        var command = new ExportMnemonicCommand(user.Id, "correct-password", "123456");
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Mnemonic.NotAvailable");
        _keyVaultServiceMock.Verify(s => s.DecryptPrivateKeyAsync(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Handle_UserNotFound_ReturnsAuthErrorWithoutVerifyingAnything()
    {
        // Arrange
        _userRepositoryMock.Setup(r => r.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync((User?)null);

        var command = new ExportMnemonicCommand(Guid.NewGuid(), "any-password", "123456");
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Auth.InvalidCredentials");
        _argon2ServiceMock.Verify(
            s => s.VerifyPassword(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<byte[]>()), Times.Never);
    }
}

public sealed class RequestMnemonicOtpCommandHandlerTests
{
    private readonly Mock<IUserRepository> _userRepositoryMock = new();
    private readonly Mock<IOtpService> _otpServiceMock = new();
    private readonly Mock<IOtpNotificationService> _otpNotificationServiceMock = new();

    private RequestMnemonicOtpCommandHandler CreateHandler() => new(
        _userRepositoryMock.Object,
        _otpServiceMock.Object,
        _otpNotificationServiceMock.Object);

    [Fact]
    public async Task Handle_ValidUser_GeneratesOtpWithMnemonicExportPurposeAndSendsIt()
    {
        // Arrange
        var user = new User
        {
            Email = "user@example.com",
            Phone = "+18095550000",
            PhoneVerified = true,
            FullName = "Test User",
            PasswordHash = "hash",
            PasswordSalt = new byte[16],
            IsActive = true
        };
        _userRepositoryMock.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);
        _otpServiceMock
            .Setup(s => s.GenerateOtpAsync(user.Id, OtpPurpose.MnemonicExport, null))
            .ReturnsAsync("654321");

        var command = new RequestMnemonicOtpCommand(user.Id);
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        _otpServiceMock.Verify(s => s.GenerateOtpAsync(user.Id, OtpPurpose.MnemonicExport, null), Times.Once);
        _otpNotificationServiceMock.Verify(
            s => s.SendOtpAsync(user.Email, user.Phone, "654321", OtpPurpose.MnemonicExport), Times.Once);
    }

    [Fact]
    public async Task Handle_UserNotFound_ReturnsErrorWithoutGeneratingOtp()
    {
        // Arrange
        _userRepositoryMock.Setup(r => r.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync((User?)null);

        var command = new RequestMnemonicOtpCommand(Guid.NewGuid());
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("User.NotFound");
        _otpServiceMock.Verify(
            s => s.GenerateOtpAsync(It.IsAny<Guid>(), It.IsAny<OtpPurpose>(), It.IsAny<string?>()), Times.Never);
    }
}
