using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using WalletApp.Application.DTOs;

namespace WalletApp.Application.Interfaces;

public interface IAdminService
{
    Task<PagedResult<AdminUserDto>> GetUsersAsync(int page, int pageSize);
    Task<bool> LockUserAsync(Guid userId, LockUserRequest request);
    Task<bool> UpdateKycStatusAsync(Guid userId, UpdateKycStatusRequest request);
    Task<PagedResult<AuditLogDto>> GetAuditLogsAsync(int page, int pageSize);
}
