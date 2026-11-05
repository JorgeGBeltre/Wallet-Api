using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using WalletApp.Application.DTOs;
using WalletApp.Application.Services;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;
using Xunit;

namespace WalletApp.UnitTests.Admin;

public class AdminServiceTests
{
    private readonly Mock<IUserRepository> _userRepo = new();
    private readonly Mock<IAuditLogRepository> _auditLogRepo = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly AdminService _sut;

    public AdminServiceTests()
    {
        _sut = new AdminService(
            _userRepo.Object,
            _auditLogRepo.Object,
            _unitOfWork.Object);
    }

    [Fact]
    public async Task LockUserAsync_WhenUserExists_UpdatesUserLockStatusAndSavesChanges()
    {
        var user = new User { IsLocked = false };
        _userRepo.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);

        var request = new LockUserRequest(Lock: true, LockDurationMinutes: 60);

        var result = await _sut.LockUserAsync(user.Id, request);

        result.Should().BeTrue();
        user.IsLocked.Should().BeTrue();
        user.LockedUntil.Should().NotBeNull();
        _userRepo.Verify(r => r.Update(user), Times.Once);
        _unitOfWork.Verify(u => u.SaveChangesAsync(default), Times.Once);
    }

    [Fact]
    public async Task UpdateKycStatusAsync_WhenUserExists_UpdatesKycStatusAndSavesChanges()
    {
        var user = new User { KycStatus = "PENDING" };
        _userRepo.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);

        var request = new UpdateKycStatusRequest("APPROVED");

        var result = await _sut.UpdateKycStatusAsync(user.Id, request);

        result.Should().BeTrue();
        user.KycStatus.Should().Be("APPROVED");
        _userRepo.Verify(r => r.Update(user), Times.Once);
        _unitOfWork.Verify(u => u.SaveChangesAsync(default), Times.Once);
    }

    [Fact]
    public async Task UpdateKycStatusAsync_WhenVerifiedProvided_NormalizesToApproved()
    {
        var user = new User { KycStatus = "PENDING" };
        _userRepo.Setup(r => r.GetByIdAsync(user.Id)).ReturnsAsync(user);

        var result = await _sut.UpdateKycStatusAsync(user.Id, new UpdateKycStatusRequest("VERIFIED"));

        result.Should().BeTrue();
        user.KycStatus.Should().Be("APPROVED");
    }

    [Fact]
    public async Task GetUsersAsync_ReturnsPagedUsers()
    {
        var users = new List<User>
        {
            new User { Email = "user1@example.com", FullName = "User One", CreatedAt = DateTime.UtcNow },
            new User { Email = "user2@example.com", FullName = "User Two", CreatedAt = DateTime.UtcNow.AddMinutes(-5) }
        };
        _userRepo.Setup(r => r.GetPagedAsync(1, 10)).ReturnsAsync((users, 2));

        var pagedResult = await _sut.GetUsersAsync(page: 1, pageSize: 10);

        pagedResult.TotalCount.Should().Be(2);
        pagedResult.Items.Should().HaveCount(2);
    }
}
