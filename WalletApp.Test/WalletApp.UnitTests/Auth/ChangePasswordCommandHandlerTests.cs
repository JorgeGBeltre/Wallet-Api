using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using WalletApp.Application.Auth.Commands.ChangePassword;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;
using Xunit;

namespace WalletApp.UnitTests.Auth;

public sealed class ChangePasswordCommandHandlerTests
{
    private readonly Mock<IUserRepository> _userRepositoryMock = new();
    private readonly Mock<IUserSessionRepository> _sessionRepositoryMock = new();
    private readonly Mock<IArgon2Service> _argon2ServiceMock = new();
    private readonly Mock<ITokenBlacklist> _tokenBlacklistMock = new();
    private readonly Mock<IAuditLogRepository> _auditLogRepositoryMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();

    private ChangePasswordCommandHandler CreateHandler() => new(
        _userRepositoryMock.Object,
        _sessionRepositoryMock.Object,
        _argon2ServiceMock.Object,
        _tokenBlacklistMock.Object,
        _auditLogRepositoryMock.Object,
        _unitOfWorkMock.Object);

    [Fact]
    public async Task Handle_UserNotFound_ReturnsError()
    {
        // Arrange
        var userId = Guid.NewGuid();
        _userRepositoryMock.Setup(r => r.GetByIdAsync(userId)).ReturnsAsync((User?)null);
        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(new ChangePasswordCommand(userId, "OldPassword1!", "NewPassword2!"), CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.Error.Code.Should().Be("User.NotFound");
    }

    [Fact]
    public async Task Handle_InvalidCurrentPassword_ReturnsError()
    {
        // Arrange
        var user = new User
        {
            Email = "test@example.com",
            FullName = "Test User",
            PasswordHash = "existing-hash",
            PasswordSalt = new byte[16]
        };
        var userId = user.Id;
        _userRepositoryMock.Setup(r => r.GetByIdAsync(userId)).ReturnsAsync(user);
        _argon2ServiceMock.Setup(a => a.VerifyPassword("WrongPassword1!", user.PasswordHash, user.PasswordSalt)).Returns(false);

        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(new ChangePasswordCommand(userId, "WrongPassword1!", "NewPassword2!"), CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.Error.Code.Should().Be("Auth.InvalidCurrentPassword");
    }

    [Fact]
    public async Task Handle_ValidCurrentPassword_UpdatesPassword_RevokesActiveSessions_AndRevokesTokens()
    {
        // Arrange
        var user = new User
        {
            Email = "test@example.com",
            FullName = "Test User",
            PasswordHash = "old-hash",
            PasswordSalt = new byte[16]
        };
        var userId = user.Id;
        _userRepositoryMock.Setup(r => r.GetByIdAsync(userId)).ReturnsAsync(user);
        _argon2ServiceMock.Setup(a => a.VerifyPassword("OldPassword1!", "old-hash", user.PasswordSalt)).Returns(true);
        _argon2ServiceMock.Setup(a => a.HashPassword("NewPassword2!", It.IsAny<byte[]>())).Returns("new-hashed-password");

        var session1 = new UserSession { UserId = userId, IsActive = true };
        var session2 = new UserSession { UserId = userId, IsActive = true };
        _sessionRepositoryMock
            .Setup(r => r.FindAsync(It.IsAny<Expression<Func<UserSession, bool>>>()))
            .ReturnsAsync(new List<UserSession> { session1, session2 });

        var handler = CreateHandler();

        // Act
        var result = await handler.Handle(new ChangePasswordCommand(userId, "OldPassword1!", "NewPassword2!"), CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        user.PasswordHash.Should().Be("new-hashed-password");

        // Verify active sessions were deactivated
        session1.IsActive.Should().BeFalse();
        session2.IsActive.Should().BeFalse();
        _sessionRepositoryMock.Verify(r => r.Update(session1), Times.Once);
        _sessionRepositoryMock.Verify(r => r.Update(session2), Times.Once);

        // Verify tokens were revoked
        _tokenBlacklistMock.Verify(b => b.RevokeUserTokensAsync(userId, It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()), Times.Once);

        // Verify audit log
        _auditLogRepositoryMock.Verify(a => a.AddAsync(It.Is<AuditLog>(l => l.UserId == userId && l.Action == "PASSWORD_CHANGED")), Times.Once);

        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }
}
