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

        var users = (await _userRepository.GetAllAsync()).ToList();
        var total = users.Count;

        var items = users
            .OrderByDescending(u => u.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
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

        user.KycStatus = request.KycStatus.ToUpperInvariant();
        _userRepository.Update(user);
        await _unitOfWork.SaveChangesAsync();
        return true;
    }

    public async Task<PagedResult<AuditLogDto>> GetAuditLogsAsync(int page, int pageSize)
    {
        (page, pageSize) = PagedResult<AuditLogDto>.Normalize(page, pageSize);

        var logs = (await _auditLogRepository.GetAllAsync()).ToList();
        var total = logs.Count;

        var items = logs
            .OrderByDescending(a => a.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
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
