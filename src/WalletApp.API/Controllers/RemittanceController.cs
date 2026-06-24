using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using WalletApp.Application.DTOs;
using WalletApp.Application.Remittance.Commands.SendRemittance;
using WalletApp.Application.Remittance.Queries.GetRemittanceHistory;

namespace WalletApp.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public sealed class RemittanceController : ControllerBase
{
    private readonly ISender _sender;

    public RemittanceController(ISender sender) => _sender = sender;

    private Guid CurrentUserId => Guid.Parse(User.FindFirstValue("sub")!);

    [HttpGet("history")]
    public async Task<IActionResult> GetHistory(CancellationToken ct)
    {
        var result = await _sender.Send(new GetRemittanceHistoryQuery(CurrentUserId), ct);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }

    [HttpPost("send")]
    public async Task<IActionResult> Send([FromBody] RemittanceRequest request, CancellationToken ct)
    {
        var result = await _sender.Send(new SendRemittanceCommand(CurrentUserId, request), ct);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }

    /// <summary>MonCash payment webhook — anonymous, verified by provider.</summary>
    [HttpPost("webhook/moncash")]
    [AllowAnonymous]
    public IActionResult MonCashWebhook()
    {
        // TODO: Forward to handler via MediatR notification
        return Ok();
    }
}
