using FluentAssertions;
using Moq;
using WalletApp.Application.Auth.Commands.TwoFactor.Disable;
using WalletApp.Application.Auth.Commands.TwoFactor.Enable;
using WalletApp.Application.Auth.Commands.TwoFactor.Verify;
using WalletApp.Application.Auth.Queries.Get2faStatus;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;

namespace WalletApp.UnitTests.Auth;

public sealed class TwoFactorCommandsTests
{
    private readonly Mock<IUserRepository> _userRepositoryMock = new();
    private readonly Mock<ITotpService> _totpServiceMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();

    private Enable2faCommandHandler CreateEnableHandler() => new(
        _userRepositoryMock.Object,
        _totpServiceMock.Object,
        _unitOfWorkMock.Object);

    private Verify2faCommandHandler CreateVerifyHandler() => new(
        _userRepositoryMock.Object,
        _totpServiceMock.Object,
        _unitOfWorkMock.Object);

    private Disable2faCommandHandler CreateDisableHandler() => new(
        _userRepositoryMock.Object,
        _totpServiceMock.Object,
        _unitOfWorkMock.Object);

    [Fact]
    public async Task Enable_WhenNotYetEnabled_GeneratesAndPersistsSecret_ButLeavesDisabled()
    {
        // Arrange
        var user = new User { Email = "test@example.com", TotpEnabled = false };
        _userRepositoryMock.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);
        _totpServiceMock.Setup(s => s.GenerateSecret()).Returns("JBSWY3DPEHPK3PXP");
        _totpServiceMock
            .Setup(s => s.BuildOtpAuthUri("JBSWY3DPEHPK3PXP", user.Email, It.IsAny<string>()))
            .Returns("otpauth://totp/WalletApp:test@example.com?secret=JBSWY3DPEHPK3PXP&issuer=WalletApp");
        _unitOfWorkMock.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var handler = CreateEnableHandler();
        var command = new Enable2faCommand(user.Id);

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Secret.Should().Be("JBSWY3DPEHPK3PXP");
        result.Value.OtpauthUri.Should().StartWith("otpauth://totp/");
        user.TotpSecret.Should().Be("JBSWY3DPEHPK3PXP");
        user.TotpEnabled.Should().BeFalse();
        _userRepositoryMock.Verify(r => r.Update(user), Times.AtLeastOnce);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.AtLeastOnce);
    }

    [Fact]
    public async Task Enable_WhenAlreadyEnabled_ReturnsFailure()
    {
        // Arrange
        var user = new User { Email = "test@example.com", TotpEnabled = true, TotpSecret = "EXISTINGSECRET" };
        _userRepositoryMock.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);

        var handler = CreateEnableHandler();
        var command = new Enable2faCommand(user.Id);

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("TwoFactor.AlreadyEnabled");
        _totpServiceMock.Verify(s => s.GenerateSecret(), Times.Never);
    }

    [Fact]
    public async Task Verify_WithValidCode_EnablesTwoFactor()
    {
        // Arrange
        var user = new User { Email = "test@example.com", TotpEnabled = false, TotpSecret = "JBSWY3DPEHPK3PXP" };
        _userRepositoryMock.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);
        _totpServiceMock.Setup(s => s.VerifyCode(user.TotpSecret, "123456")).Returns(true);
        _unitOfWorkMock.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var handler = CreateVerifyHandler();
        var command = new Verify2faCommand(user.Id, "123456");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        user.TotpEnabled.Should().BeTrue();
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.AtLeastOnce);
    }

    [Fact]
    public async Task Verify_WithInvalidCode_ReturnsFailure_AndDoesNotEnable()
    {
        // Arrange
        var user = new User { Email = "test@example.com", TotpEnabled = false, TotpSecret = "JBSWY3DPEHPK3PXP" };
        _userRepositoryMock.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);
        _totpServiceMock.Setup(s => s.VerifyCode(user.TotpSecret, "000000")).Returns(false);

        var handler = CreateVerifyHandler();
        var command = new Verify2faCommand(user.Id, "000000");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("TwoFactor.InvalidCode");
        user.TotpEnabled.Should().BeFalse();
    }

    [Fact]
    public async Task Verify_WhenNoPendingSecret_ReturnsFailure()
    {
        // Arrange
        var user = new User { Email = "test@example.com", TotpEnabled = false, TotpSecret = null };
        _userRepositoryMock.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);

        var handler = CreateVerifyHandler();
        var command = new Verify2faCommand(user.Id, "123456");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("TwoFactor.NotInitialized");
        _totpServiceMock.Verify(s => s.VerifyCode(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Disable_WithValidCode_ClearsSecretAndDisables()
    {
        // Arrange
        var user = new User { Email = "test@example.com", TotpEnabled = true, TotpSecret = "JBSWY3DPEHPK3PXP" };
        _userRepositoryMock.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);
        _totpServiceMock.Setup(s => s.VerifyCode(user.TotpSecret, "654321")).Returns(true);
        _unitOfWorkMock.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var handler = CreateDisableHandler();
        var command = new Disable2faCommand(user.Id, "654321");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        user.TotpEnabled.Should().BeFalse();
        user.TotpSecret.Should().BeNull();
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.AtLeastOnce);
    }

    [Fact]
    public async Task Disable_WithInvalidCode_ReturnsFailure_AndDoesNotClear()
    {
        // Arrange
        var user = new User { Email = "test@example.com", TotpEnabled = true, TotpSecret = "JBSWY3DPEHPK3PXP" };
        _userRepositoryMock.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);
        _totpServiceMock.Setup(s => s.VerifyCode(user.TotpSecret, "999999")).Returns(false);

        var handler = CreateDisableHandler();
        var command = new Disable2faCommand(user.Id, "999999");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("TwoFactor.InvalidCode");
        user.TotpEnabled.Should().BeTrue();
        user.TotpSecret.Should().Be("JBSWY3DPEHPK3PXP");
    }

    [Fact]
    public async Task Disable_WhenNotEnabled_ReturnsFailure()
    {
        // Arrange
        var user = new User { Email = "test@example.com", TotpEnabled = false, TotpSecret = null };
        _userRepositoryMock.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);

        var handler = CreateDisableHandler();
        var command = new Disable2faCommand(user.Id, "123456");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("TwoFactor.NotEnabled");
        _totpServiceMock.Verify(s => s.VerifyCode(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetStatus_ReturnsCurrentTotpState(bool enabled)
    {
        var user = new User { Email = "status@example.com", TotpEnabled = enabled };
        _userRepositoryMock.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);

        var handler = new Get2faStatusQueryHandler(_userRepositoryMock.Object);
        var result = await handler.Handle(new Get2faStatusQuery(user.Id), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.TotpEnabled.Should().Be(enabled);
    }
}
