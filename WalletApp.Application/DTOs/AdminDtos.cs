using System;
using System.Collections.Generic;

namespace WalletApp.Application.DTOs;

public record AdminUserDto(
    Guid Id,
    string Email,
    string FullName,
    string Phone,
    string KycStatus,
    bool IsActive,
    bool IsLocked,
    DateTime? LockedUntil,
    DateTime? LastLoginAt,
    DateTime CreatedAt,
    List<string> Roles);

public record LockUserRequest(bool Lock, int LockDurationMinutes = 60);

public record UpdateKycStatusRequest(string KycStatus);

public record AuditLogDto(
    Guid Id,
    Guid? UserId,
    string Action,
    string? ResourceType,
    string? ResourceId,
    string? IpAddress,
    string Severity,
    DateTime CreatedAt);
