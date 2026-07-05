using Microsoft.Extensions.Configuration;
using WalletApp.Application.DTOs;
using WalletApp.Application.Services;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;

namespace WalletApp.UnitTests.Security;

public sealed class KycWebhookServiceTests
{
    private readonly Mock<IUserRepository> _users = new();
    private readonly Mock<IAuditLogRepository> _audit = new();
    private readonly Mock<IUnitOfWork> _uow = new();
    private readonly KycService _sut;

    public KycWebhookServiceTests()
    {
        _audit.Setup(a => a.AddAsync(It.IsAny<AuditLog>())).Returns(Task.CompletedTask);
        IConfiguration config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        _sut = new KycService(_users.Object, _audit.Object, _uow.Object, config);
    }

    [Fact]
    public async Task ProcessWebhook_Approved_SetsStatusAndWritesAudit()
    {
        var user = new User { KycStatus = "PENDING" };
        _users.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);

        await _sut.ProcessWebhookAsync(new KycWebhookPayload { UserId = user.Id.ToString(), Status = "approved" });

        user.KycStatus.Should().Be("APPROVED");
        _audit.Verify(a => a.AddAsync(It.IsAny<AuditLog>()), Times.Once);
        _uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ProcessWebhook_WhenAlreadyInTargetStatus_IsIdempotent()
    {
        var user = new User { KycStatus = "APPROVED" };
        _users.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);

        // Redelivered "approved" event must not write a duplicate audit log or re-save.
        await _sut.ProcessWebhookAsync(new KycWebhookPayload { UserId = user.Id.ToString(), Status = "approved" });

        _audit.Verify(a => a.AddAsync(It.IsAny<AuditLog>()), Times.Never);
        _uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ProcessWebhook_WithInvalidUserId_Throws()
    {
        var act = () => _sut.ProcessWebhookAsync(new KycWebhookPayload { UserId = "not-a-guid", Status = "approved" });

        await act.Should().ThrowAsync<ArgumentException>();
    }
}
