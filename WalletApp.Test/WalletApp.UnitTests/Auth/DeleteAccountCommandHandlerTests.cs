using System.Linq.Expressions;
using FluentAssertions;
using Moq;
using WalletApp.Application.Auth.Commands.DeleteAccount;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;

namespace WalletApp.UnitTests.Auth;

public sealed class DeleteAccountCommandHandlerTests
{
    private readonly Mock<IUserRepository> _userRepositoryMock = new();
    private readonly Mock<IUserSessionRepository> _sessionRepositoryMock = new();
    private readonly Mock<ICardRepository> _cardRepositoryMock = new();
    private readonly Mock<IArgon2Service> _argon2ServiceMock = new();
    private readonly Mock<ITokenBlacklist> _tokenBlacklistMock = new();
    private readonly Mock<IAuditLogRepository> _auditLogRepositoryMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();

    private DeleteAccountCommandHandler CreateHandler() => new(
        _userRepositoryMock.Object,
        _sessionRepositoryMock.Object,
        _cardRepositoryMock.Object,
        _argon2ServiceMock.Object,
        _tokenBlacklistMock.Object,
        _auditLogRepositoryMock.Object,
        _unitOfWorkMock.Object);

    [Fact]
    public async Task Handle_PasswordAccountWithWrongPassword_DeniesDeletion()
    {
        var user = new User
        {
            Email = "alice@example.com",
            PasswordHash = "stored_hash",
            PasswordSalt = new byte[] { 1, 2, 3, 4 },
            IsActive = true
        };
        _userRepositoryMock.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);
        _argon2ServiceMock
            .Setup(s => s.VerifyPassword("wrong", user.PasswordHash, user.PasswordSalt))
            .Returns(false);

        var handler = CreateHandler();
        var result = await handler.Handle(
            new DeleteAccountCommand(user.Id, "wrong", null, null, "127.0.0.1"),
            CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Auth.InvalidCredentials");
        user.IsDeleted.Should().BeFalse();
        _userRepositoryMock.Verify(r => r.Remove(It.IsAny<User>()), Times.Never);
    }

    [Fact]
    public async Task Handle_PasswordAccountWithValidPassword_ScrubsPiiRevokesSessionsAndSoftDeletes()
    {
        var user = new User
        {
            Email = "alice@example.com",
            Phone = "+18095550000",
            FullName = "Alice Doe",
            PasswordHash = "stored_hash",
            PasswordSalt = new byte[] { 1, 2, 3, 4 },
            TotpEnabled = true,
            TotpSecret = "SECRET",
            EncryptedMnemonic = "CIPHERTEXT",
            IsActive = true,
            AccountStatus = "ACTIVE"
        };
        var session = new UserSession { UserId = user.Id, IsActive = true };
        var card = new Card { UserId = user.Id, CardToken = "pm_live_123", CardholderName = "Alice Doe", IsActive = true, IsDefault = true };

        _userRepositoryMock.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);
        _argon2ServiceMock
            .Setup(s => s.VerifyPassword("CorrectPass1!", user.PasswordHash, user.PasswordSalt))
            .Returns(true);
        _sessionRepositoryMock
            .Setup(r => r.FindAsync(It.IsAny<Expression<Func<UserSession, bool>>>()))
            .ReturnsAsync(new[] { session });
        _cardRepositoryMock
            .Setup(r => r.FindAsync(It.IsAny<Expression<Func<Card, bool>>>()))
            .ReturnsAsync(new[] { card });
        _unitOfWorkMock.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var handler = CreateHandler();
        var result = await handler.Handle(
            new DeleteAccountCommand(user.Id, "CorrectPass1!", null, null, "192.168.2.190"),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        user.Email.Should().EndWith("@deleted.invalid");
        user.Phone.Should().BeEmpty();
        user.FullName.Should().Be("Deleted User");
        user.PasswordHash.Should().BeEmpty();
        user.TotpEnabled.Should().BeFalse();
        user.TotpSecret.Should().BeNull();
        user.EncryptedMnemonic.Should().BeNull();
        user.IsActive.Should().BeFalse();
        user.AccountStatus.Should().Be("DELETED");
        user.IsDeleted.Should().BeTrue();

        session.IsActive.Should().BeFalse();
        card.IsActive.Should().BeFalse();
        card.IsDefault.Should().BeFalse();
        card.CardToken.Should().StartWith("del_");

        _tokenBlacklistMock.Verify(b => b.RevokeUserTokensAsync(user.Id, It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()), Times.Once);
        _userRepositoryMock.Verify(r => r.Remove(user), Times.Once);
        _auditLogRepositoryMock.Verify(a => a.AddAsync(It.Is<AuditLog>(l => l.Action == "ACCOUNT_DELETED")), Times.Once);
    }

    [Fact]
    public async Task Handle_PasswordlessAccountWithoutConfirmation_DeniesDeletion()
    {
        var user = new User
        {
            Email = "phoneuser@walletapp.internal",
            Phone = "+18095559999",
            PasswordHash = string.Empty,
            PasswordSalt = Array.Empty<byte>(),
            IsActive = true
        };
        _userRepositoryMock.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);

        var handler = CreateHandler();
        var result = await handler.Handle(
            new DeleteAccountCommand(user.Id, null, null, "NOPE", "127.0.0.1"),
            CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Auth.ConfirmationRequired");
    }

    [Fact]
    public async Task Handle_PasswordlessAccountWithExplicitConfirmation_DeletesAccount()
    {
        var user = new User
        {
            Email = "phoneuser@walletapp.internal",
            Phone = "+18095559999",
            PasswordHash = string.Empty,
            PasswordSalt = Array.Empty<byte>(),
            IsActive = true
        };
        _userRepositoryMock.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);
        _sessionRepositoryMock
            .Setup(r => r.FindAsync(It.IsAny<Expression<Func<UserSession, bool>>>()))
            .ReturnsAsync(Array.Empty<UserSession>());
        _cardRepositoryMock
            .Setup(r => r.FindAsync(It.IsAny<Expression<Func<Card, bool>>>()))
            .ReturnsAsync(Array.Empty<Card>());

        var handler = CreateHandler();
        var result = await handler.Handle(
            new DeleteAccountCommand(user.Id, null, null, "ELIMINAR", "127.0.0.1"),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        user.IsDeleted.Should().BeTrue();
    }
}

