using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Interfaces;

namespace WalletApp.Application.Services;

public class AdminService : IAdminService
{
    private readonly IUserRepository _userRepository;
    private readonly IAuditLogRepository _auditLogRepository;
    private readonly IUnitOfWork _unitOfWork;

    public AdminService(
        IUserRepository userRepository,
        IAuditLogRepository auditLogRepository,
        IUnitOfWork unitOfWork)
    {
        _userRepository = userRepository;
        _auditLogRepository = auditLogRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task<PagedResult<AdminUserDto>> GetUsersAsync(int page, int pageSize)
    {
        (page, pageSize) = PagedResult<AdminUserDto>.Normalize(page, pageSize);

        var (users, total) = await _userRepository.GetPagedAsync(page, pageSize);

        var items = users
            .Select(u => new AdminUserDto(
                u.Id,
                u.Email,
                u.FullName,
                u.Phone,
                u.KycStatus,
                u.IsActive,
                u.IsLocked,
                u.LockedUntil,
                u.LastLoginAt,
                u.CreatedAt,
                u.UserRoles?.Select(ur => ur.Role?.Name ?? "User").Where(r => !string.IsNullOrEmpty(r)).ToList() ?? new List<string>()))
            .ToList();

        return new PagedResult<AdminUserDto>(items, page, pageSize, total);
    }

    public async Task<bool> LockUserAsync(Guid userId, LockUserRequest request)
    {
        var user = await _userRepository.GetByIdAsync(userId);
        if (user is null) return false;

        user.IsLocked = request.Lock;
        if (request.Lock)
        {
            user.LockedUntil = DateTime.UtcNow.AddMinutes(request.LockDurationMinutes);
        }
        else
        {
            user.LockedUntil = null;
            user.FailedLoginAttempts = 0;
        }

        _userRepository.Update(user);
        await _unitOfWork.SaveChangesAsync();
        return true;
    }

    public async Task<bool> UpdateKycStatusAsync(Guid userId, UpdateKycStatusRequest request)
    {
        var user = await _userRepository.GetByIdAsync(userId);
        if (user is null) return false;

        var normalized = request.KycStatus?.Trim().ToUpperInvariant() ?? "PENDING";
        // Normalize legacy "VERIFIED" status to canonical "APPROVED" expected by KycEnforcementBehavior & AccountActivationService.
        if (normalized == "VERIFIED")
            normalized = "APPROVED";

        user.KycStatus = normalized;
        _userRepository.Update(user);
        await _unitOfWork.SaveChangesAsync();
        return true;
    }

    public async Task<PagedResult<AuditLogDto>> GetAuditLogsAsync(int page, int pageSize)
    {
        (page, pageSize) = PagedResult<AuditLogDto>.Normalize(page, pageSize);

        var (logs, total) = await _auditLogRepository.GetPagedAsync(page, pageSize);

        var items = logs
            .Select(a => new AuditLogDto(
                a.Id,
                a.UserId,
                a.Action,
                a.ResourceType,
                a.ResourceId,
                a.IpAddress,
                a.Severity,
                a.CreatedAt))
            .ToList();

        return new PagedResult<AuditLogDto>(items, page, pageSize, total);
    }
}
