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
    private readonly IUserSessionRepository? _sessionRepository;
    private readonly ITokenBlacklist? _tokenBlacklist;

    public AdminService(
        IUserRepository userRepository,
        IAuditLogRepository auditLogRepository,
        IUnitOfWork unitOfWork,
        IUserSessionRepository? sessionRepository = null,
        ITokenBlacklist? tokenBlacklist = null)
    {
        _userRepository = userRepository;
        _auditLogRepository = auditLogRepository;
        _unitOfWork = unitOfWork;
        _sessionRepository = sessionRepository;
        _tokenBlacklist = tokenBlacklist;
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
            var durationMinutes = request.LockDurationMinutes > 0
                ? Math.Min(request.LockDurationMinutes, 525_600) // Cap at 1 year (525,600 min) to prevent DateTime overflow
                : 60;
            user.LockedUntil = DateTime.UtcNow.AddMinutes(durationMinutes);
            user.FailedLoginAttempts = 0;

            if (_sessionRepository is not null)
            {
                var activeSessions = await _sessionRepository.FindAsync(s => s.UserId == user.Id && s.IsActive);
                foreach (var session in activeSessions)
                {
                    session.IsActive = false;
                    _sessionRepository.Update(session);
                }
            }

            if (_tokenBlacklist is not null)
            {
                await _tokenBlacklist.RevokeUserTokensAsync(user.Id, TimeSpan.FromDays(1));
            }
        }
        else
        {
            user.LockedUntil = null;
            user.FailedLoginAttempts = 0;
        }

        _userRepository.Update(user);
        await _auditLogRepository.AddAsync(new Domain.Entities.AuditLog
        {
            UserId = user.Id,
            Action = request.Lock ? "ADMIN_USER_LOCKED" : "ADMIN_USER_UNLOCKED",
            ResourceType = "User",
            ResourceId = user.Id.ToString(),
            Metadata = request.Lock
                ? $"User locked until {user.LockedUntil:u}."
                : "User unlocked by administrator.",
            Severity = request.Lock ? "WARNING" : "INFO",
            CreatedAt = DateTime.UtcNow
        });
        await _unitOfWork.SaveChangesAsync();
        return true;
    }

    public async Task<bool> UpdateKycStatusAsync(Guid userId, UpdateKycStatusRequest request)
    {
        var user = await _userRepository.GetByIdAsync(userId);
        if (user is null) return false;

        var normalized = request.KycStatus?.Trim().ToUpperInvariant() ?? string.Empty;
        // Normalize legacy "VERIFIED" status to canonical "APPROVED" expected by KycEnforcementBehavior & AccountActivationService.
        if (normalized == "VERIFIED")
            normalized = "APPROVED";

        if (normalized is not ("PENDING" or "APPROVED" or "REJECTED"))
            throw new ArgumentException("KycStatus must be PENDING, APPROVED, or REJECTED.", nameof(request));

        user.KycStatus = normalized;
        _userRepository.Update(user);
        await _auditLogRepository.AddAsync(new Domain.Entities.AuditLog
        {
            UserId = user.Id,
            Action = $"ADMIN_KYC_{normalized}",
            ResourceType = "User",
            ResourceId = user.Id.ToString(),
            Metadata = $"KYC status set to {normalized} by administrator.",
            Severity = "INFO",
            CreatedAt = DateTime.UtcNow
        });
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
