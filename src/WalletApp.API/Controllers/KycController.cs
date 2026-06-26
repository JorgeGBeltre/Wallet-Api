using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using WalletApp.API.Extensions;
using WalletApp.Application.Interfaces;
using WalletApp.Application.Kyc.Commands.SubmitKyc;
using WalletApp.Application.Kyc.Queries.GetKycStatus;
using WalletApp.Application.DTOs;

namespace WalletApp.API.Controllers;

[ApiController]
[Route("api/v1/[controller]")]
[Authorize]
public sealed class KycController : ControllerBase
{
    private readonly ISender _sender;
    private readonly IWebhookSignatureValidator _signatureValidator;

    public KycController(ISender sender, IWebhookSignatureValidator signatureValidator)
    {
        _sender = sender;
        _signatureValidator = signatureValidator;
    }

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

    /// <summary>Webhook from KYC provider — no auth, verified by HMAC-SHA256 signature.</summary>
    [HttpPost("webhook")]
    [AllowAnonymous]
    public async Task<IActionResult> Webhook(CancellationToken ct)
    {
        var rawBody = await Request.ReadRawBodyAsync();
        var signature = Request.Headers["X-Kyc-Signature"].ToString();

        if (!_signatureValidator.IsValid("Kyc", rawBody, signature))
            return Unauthorized();

        // TODO: deserialize rawBody (KycWebhookPayload) and update KYC status.
        return Ok();
    }
}
