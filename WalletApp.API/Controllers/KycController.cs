using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using System.Text.Json;
using WalletApp.API.Extensions;
using WalletApp.Application.Interfaces;
using WalletApp.Application.Kyc.Commands.SubmitKyc;
using WalletApp.Application.Kyc.Queries.GetKycStatus;
using WalletApp.Application.Kyc.Queries.GetKycToken;
using WalletApp.Application.DTOs;

namespace WalletApp.API.Controllers;

[ApiController]
[Route("api/v1/[controller]")]
[Authorize]
public sealed class KycController : ControllerBase
{
    private readonly ISender _sender;
    private readonly IWebhookSignatureValidator _signatureValidator;
    private readonly IKycService _kycService;
    private readonly ILogger<KycController> _logger;
    private readonly IConfiguration? _configuration;

    public KycController(
        ISender sender,
        IWebhookSignatureValidator signatureValidator,
        IKycService kycService,
        ILogger<KycController> logger,
        IConfiguration? configuration = null)
    {
        _sender = sender;
        _signatureValidator = signatureValidator;
        _kycService = kycService;
        _logger = logger;
        _configuration = configuration;
    }

    private Guid CurrentUserId => Guid.Parse(User.FindFirstValue("sub")!);

    [HttpGet("status")]
    public async Task<IActionResult> GetStatus(CancellationToken ct)
    {
        var result = await _sender.Send(new GetKycStatusQuery(CurrentUserId), ct);
        return result.IsSuccess ? Ok(result.Value) : NotFound(result.Error);
    }

    /// <summary>
    /// SDK token used by the client to launch the KYC provider's verification flow.
    /// Returns an honest "Kyc.NotConfigured" failure until a real provider is wired up —
    /// never a fabricated token.
    /// </summary>
    [HttpGet("token")]
    public async Task<IActionResult> GetToken(CancellationToken ct)
    {
        var result = await _sender.Send(new GetKycTokenQuery(CurrentUserId), ct);
        return result.IsSuccess ? Ok(result.Value) : BadRequest(result.Error);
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
        if (string.Equals(_configuration?["Kyc:Provider"], "manual", StringComparison.OrdinalIgnoreCase))
            return Unauthorized(new { Message = "External KYC webhooks are disabled when Kyc:Provider is manual." });

        var rawBody = await Request.ReadRawBodyAsync();
        var signature = Request.Headers["X-Kyc-Signature"].ToString();

        if (!_signatureValidator.IsValid("Kyc", rawBody, signature))
            return Unauthorized();

        KycWebhookPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<KycWebhookPayload>(
                rawBody, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch (JsonException)
        {
            return BadRequest(new { Message = "Malformed KYC webhook payload." });
        }

        if (payload is null || string.IsNullOrWhiteSpace(payload.UserId))
            return BadRequest(new { Message = "KYC webhook payload missing required fields." });

        try
        {
            // Updates the user's KYC status; idempotent, so a redelivered event is safe.
            await _kycService.ProcessWebhookAsync(payload);
        }
        catch (Exception ex) when (ex is ArgumentException or KeyNotFoundException)
        {
            // Understood but unactionable (bad/unknown user) — ack with 200 so the provider
            // stops retrying instead of hammering the endpoint.
            _logger.LogWarning(ex, "KYC webhook could not be applied for user {UserId}", payload.UserId);
        }

        return Ok();
    }
}
