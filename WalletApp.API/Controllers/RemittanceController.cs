using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.Security.Claims;
using System.Text.Json;
using WalletApp.API.Extensions;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Application.Remittance.Commands.ProcessMonCashWebhook;
using WalletApp.Application.Remittance.Commands.SendRemittance;
using WalletApp.Application.Remittance.Queries.GetRemittanceHistory;

namespace WalletApp.API.Controllers;

[ApiController]
[Route("api/v1/[controller]")]
[Authorize]
public sealed class RemittanceController : ControllerBase
{
    private readonly ISender _sender;
    private readonly IWebhookSignatureValidator _signatureValidator;
    private readonly ILogger<RemittanceController> _logger;

    private static readonly JsonSerializerOptions s_webhookJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public RemittanceController(
        ISender sender, IWebhookSignatureValidator signatureValidator, ILogger<RemittanceController> logger)
    {
        _sender = sender;
        _signatureValidator = signatureValidator;
        _logger = logger;
    }

    private Guid CurrentUserId => Guid.Parse(User.FindFirstValue("sub")!);

    [HttpGet("history")]
    public async Task<IActionResult> GetHistory(
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        var result = await _sender.Send(new GetRemittanceHistoryQuery(CurrentUserId, page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }

    [HttpPost("send")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> Send([FromBody] RemittanceRequest request, CancellationToken ct)
    {
        var result = await _sender.Send(new SendRemittanceCommand(CurrentUserId, request), ct);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
    }

    /// <summary>MonCash payment webhook — anonymous, verified by HMAC-SHA256 signature.</summary>
    [HttpPost("webhook/moncash")]
    [AllowAnonymous]
    public async Task<IActionResult> MonCashWebhook(CancellationToken ct)
    {
        var rawBody = await Request.ReadRawBodyAsync();
        var signature = Request.Headers["X-MonCash-Signature"].ToString();

        if (!_signatureValidator.IsValid("MonCash", rawBody, signature))
            return Unauthorized();

        MonCashWebhookPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<MonCashWebhookPayload>(rawBody, s_webhookJsonOptions);
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "MonCash webhook payload could not be parsed.");
            return Ok();
        }

        if (payload is null || string.IsNullOrWhiteSpace(payload.OrderId))
        {
            _logger.LogWarning("MonCash webhook payload was empty or missing an order id.");
            return Ok();
        }

        var result = await _sender.Send(new ProcessMonCashWebhookCommand(payload), ct);
        if (result.IsFailure)
            _logger.LogWarning("MonCash webhook not settled: {Error}", result.Error.Description);

        // Always 200 for understood requests (settled, already-final, or unmatched reference)
        // so MonCash stops retrying the delivery.
        return Ok();
    }
}
