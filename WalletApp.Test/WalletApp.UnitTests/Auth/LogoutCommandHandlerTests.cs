using System.Linq.Expressions;
using FluentAssertions;
using Moq;
using WalletApp.Application.Auth.Commands.Logout;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;
using Xunit;

namespace WalletApp.UnitTests.Auth;

public sealed class LogoutCommandHandlerTests
{
    private readonly Mock<IUserSessionRepository> _sessionRepositoryMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();

    private LogoutCommandHandler CreateHandler() => new(
        _sessionRepositoryMock.Object,
        _unitOfWorkMock.Object);

    [Fact]
    public async Task Handle_EmptyRefreshToken_ReturnsSuccessImmediately()
    {
        // Arrange
        var handler = CreateHandler();
        var command = new LogoutCommand(null, Guid.NewGuid());

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        _sessionRepositoryMock.Verify(s => s.FindAsync(It.IsAny<Expression<Func<UserSession, bool>>>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WithValidTokenAndUserId_DeactivatesSession()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var rawRefreshToken = "my-secret-refresh-token";
        var hash = BCrypt.Net.BCrypt.HashPassword(rawRefreshToken);

        var matchingSession = new UserSession
        {
            UserId = userId,
            RefreshTokenHash = hash,
            IsActive = true,
            ExpiresAt = DateTime.UtcNow.AddDays(7)
        };

        _sessionRepositoryMock
            .Setup(s => s.FindAsync(It.IsAny<Expression<Func<UserSession, bool>>>()))
            .ReturnsAsync(new List<UserSession> { matchingSession });

        var handler = CreateHandler();
        var command = new LogoutCommand(rawRefreshToken, userId);

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsSuccess.Should().BeTrue();
        matchingSession.IsActive.Should().BeFalse();
        _sessionRepositoryMock.Verify(s => s.Update(matchingSession), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WithInvalidToken_ReturnsRefreshInvalid()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var rawRefreshToken = "invalid-token";
        var differentHash = BCrypt.Net.BCrypt.HashPassword("some-other-token");

        var session = new UserSession
        {
            UserId = userId,
            RefreshTokenHash = differentHash,
            IsActive = true,
            ExpiresAt = DateTime.UtcNow.AddDays(7)
        };

        _sessionRepositoryMock
            .Setup(s => s.FindAsync(It.IsAny<Expression<Func<UserSession, bool>>>()))
            .ReturnsAsync(new List<UserSession> { session });

        var handler = CreateHandler();
        var command = new LogoutCommand(rawRefreshToken, userId);

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Token.RefreshInvalid");
        session.IsActive.Should().BeTrue();
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}
