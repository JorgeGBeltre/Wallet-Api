using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Threading.Tasks;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;

namespace WalletApp.API.Controllers;

[ApiController]
[Route("api/v1/[controller]")]
[Authorize(Roles = "Administrator,Admin")]
public sealed class AdminController : ControllerBase
{
    private readonly IAdminService _adminService;

    public AdminController(IAdminService adminService)
    {
        _adminService = adminService;
    }

    /// <summary>
    /// Returns paginated list of system users and their verification/lock status.
    /// </summary>
    [HttpGet("users")]
    public async Task<IActionResult> GetUsers([FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        var result = await _adminService.GetUsersAsync(page, pageSize);
        return Ok(result);
    }

    /// <summary>
    /// Locks or unlocks a user account (IsLocked).
    /// </summary>
    [HttpPost("users/{userId:guid}/lock")]
    public async Task<IActionResult> LockUser(Guid userId, [FromBody] LockUserRequest request)
    {
        var currentAdminSub = User.FindFirst("sub")?.Value;
        if (request.Lock && Guid.TryParse(currentAdminSub, out var currentAdminId) && currentAdminId == userId)
        {
            return BadRequest(new { Message = "Administrators cannot lock their own account." });
        }

        var success = await _adminService.LockUserAsync(userId, request);
        return success ? Ok() : NotFound();
    }

    /// <summary>
    /// Manually updates a user's KYC status (PENDING, VERIFIED, REJECTED).
    /// </summary>
    [HttpPost("users/{userId:guid}/kyc-status")]
    public async Task<IActionResult> UpdateKycStatus(Guid userId, [FromBody] UpdateKycStatusRequest request)
    {
        try
        {
            var success = await _adminService.UpdateKycStatusAsync(userId, request);
            return success ? Ok() : NotFound();
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { Message = ex.Message });
        }
    }

    /// <summary>
    /// Returns paginated list of audit logs across the system.
    /// </summary>
    [HttpGet("audit-logs")]
    public async Task<IActionResult> GetAuditLogs([FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        var result = await _adminService.GetAuditLogsAsync(page, pageSize);
        return Ok(result);
    }
}
