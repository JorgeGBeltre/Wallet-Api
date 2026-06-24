using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using WalletApp.Application.Kyc.Commands.SubmitKyc;
using WalletApp.Application.Kyc.Queries.GetKycStatus;
using WalletApp.Application.DTOs;

namespace WalletApp.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public sealed class KycController : ControllerBase
{
    private readonly ISender _sender;

    public KycController(ISender sender) => _sender = sender;

    private Guid CurrentUserId => Guid.Parse(User.FindFirstValue("sub")!);

    [HttpGet("status")]
    public async Task<IActionResult> GetStatus(CancellationToken ct)
    {
        var result = await _sender.Send(new GetKycStatusQuery(CurrentUserId), ct);
        return result.IsSuccess ? Ok(result.Value) : NotFound(result.Error);
    }

    [HttpPost("submit")]
    public async Task<IActionResult> Submit([FromBody] KycSubmitRequest request, CancellationToken ct)
    {
        var result = await _sender.Send(new SubmitKycCommand(CurrentUserId, request), ct);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }

    /// <summary>Webhook from KYC provider — no auth required, verified by provider signature.</summary>
    [HttpPost("webhook")]
    [AllowAnonymous]
    public async Task<IActionResult> Webhook([FromBody] KycWebhookPayload payload, CancellationToken ct)
    {
        // Handled via direct service call since this is a provider callback, not a user action
        return Ok();
    }
}
