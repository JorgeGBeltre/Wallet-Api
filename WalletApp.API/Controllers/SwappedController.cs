using System;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WalletApp.API.Extensions;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;

namespace WalletApp.API.Controllers
{
    [ApiController]
    [Route("api/v1/[controller]")]
    public class SwappedController : ControllerBase
    {
        private readonly ISwappedService _swappedService;
        private readonly ILedgerService _ledgerService;
        private readonly IPaymentService _paymentService;
        private readonly IHostEnvironment? _env;
        private readonly ILogger<SwappedController>? _logger;
        private readonly WalletApp.Domain.Interfaces.IAuditLogRepository? _auditLogRepository;
        private readonly WalletApp.Domain.Interfaces.IUnitOfWork? _unitOfWork;

        public SwappedController(
            ISwappedService swappedService,
            ILedgerService ledgerService,
            IPaymentService paymentService,
            IHostEnvironment? env = null,
            ILogger<SwappedController>? logger = null,
            WalletApp.Domain.Interfaces.IAuditLogRepository? auditLogRepository = null,
            WalletApp.Domain.Interfaces.IUnitOfWork? unitOfWork = null)
        {
            _swappedService = swappedService;
            _ledgerService = ledgerService;
            _paymentService = paymentService;
            _env = env;
            _logger = logger;
            _auditLogRepository = auditLogRepository;
            _unitOfWork = unitOfWork;
        }

        private string SafeErrorMessage(Exception ex, string productionFallback)
            => _env?.IsProduction() == true ? productionFallback : ex.Message;

        private Guid CurrentUserId => Guid.Parse(User.FindFirstValue("sub")!);
        private string? CurrentUserEmail => User.FindFirstValue("email") ?? User.FindFirstValue(ClaimTypes.Email);

        /// <summary>
        /// Generates a signed On-ramp widget URL to allow the user to purchase crypto.
        /// </summary>
        [Authorize]
        [HttpPost("onramp-url")]
        [EnableRateLimiting("auth")]
        public async Task<IActionResult> GetOnrampWidgetUrl([FromBody] SwappedGetWidgetUrlRequest request)
        {
            try
            {
                var response = await _swappedService.GetOnrampWidgetUrlAsync(CurrentUserId, CurrentUserEmail, request);
                return Ok(response);
            }
            catch (Exception ex)
            {
                return BadRequest(new { Message = SafeErrorMessage(ex, "Unable to generate on-ramp URL.") });
            }
        }

        /// <summary>
        /// Generates a signed Off-ramp widget URL to allow the user to sell crypto.
        /// </summary>
        [Authorize]
        [HttpPost("offramp-url")]
        [EnableRateLimiting("auth")]
        public async Task<IActionResult> GetOfframpWidgetUrl([FromBody] SwappedGetOfframpWidgetUrlRequest request)
        {
            try
            {
                var response = await _swappedService.GetOfframpWidgetUrlAsync(CurrentUserId, CurrentUserEmail, request);
                return Ok(response);
            }
            catch (Exception ex)
            {
                return BadRequest(new { Message = SafeErrorMessage(ex, "Unable to generate off-ramp URL.") });
            }
        }

        /// <summary>
        /// Retrieves live pricing, fees, and conversion calculations from Swapped.
        /// </summary>
        [Authorize]
        [HttpPost("pricing")]
        public async Task<IActionResult> GetPricing([FromBody] SwappedPricingRequest request)
        {
            try
            {
                var response = await _swappedService.GetPricingAsync(request);
                return Ok(response);
            }
            catch (Exception ex)
            {
                return BadRequest(new { Message = SafeErrorMessage(ex, "Unable to fetch pricing.") });
            }
        }

        /// <summary>
        /// Gets available payment methods for a country/region from Swapped.
        /// </summary>
        [Authorize]
        [HttpGet("payment-methods")]
        public async Task<IActionResult> GetPaymentMethods([FromQuery] string? region)
        {
            try
            {
                var methods = await _swappedService.GetPaymentMethodsAsync(region);
                return Ok(methods);
            }
            catch (Exception ex)
            {
                return BadRequest(new { Message = SafeErrorMessage(ex, "Unable to fetch payment methods.") });
            }
        }

        /// <summary>
        /// Checks the status of an order on Swapped.
        /// </summary>
        [Authorize]
        [HttpPost("order-status")]
        public async Task<IActionResult> GetOrderStatus([FromBody] SwappedOrderStatusRequest request)
        {
            try
            {
                if (request is null || string.IsNullOrWhiteSpace(request.OrderId))
                    return BadRequest(new { Message = "OrderId is required." });

                var response = await _swappedService.GetOrderStatusAsync(request.OrderId);
                if (response?.Data is not null)
                {
                    if (!Guid.TryParse(response.Data.ExternalCustomerId, out var ownerId) || ownerId != CurrentUserId)
                    {
                        return Forbid();
                    }
                }

                return Ok(response);
            }
            catch (Exception ex)
            {
                return BadRequest(new { Message = SafeErrorMessage(ex, "Unable to retrieve order status.") });
            }
        }

        /// <summary>
        /// Swapped.com webhook endpoint. Authenticity is validated using the HMAC-SHA256 signature header.
        /// </summary>
        [HttpPost("webhook")]
        [AllowAnonymous]
        public async Task<IActionResult> SwappedWebhook()
        {
            var rawBody = await Request.ReadRawBodyAsync();
            var signature = Request.Headers["signature"].ToString();
            if (string.IsNullOrEmpty(signature))
                signature = Request.Headers["Signature"].ToString();

            if (string.IsNullOrEmpty(signature))
                return BadRequest(new { Message = "Missing signature header" });

            SwappedWebhookEventResponse? evResult;
            try
            {
                evResult = await _swappedService.ProcessWebhookAsync(rawBody, signature);
            }
            catch (UnauthorizedAccessException)
            {
                return Unauthorized(new { Message = "Signature verification failed" });
            }
            catch (Exception ex)
            {
                return BadRequest(new { Message = SafeErrorMessage(ex, "Invalid webhook payload.") });
            }

            if (evResult is null)
                return Ok();

            switch (evResult.Action)
            {
                case SwappedLedgerAction.Credit:
                    if (evResult.UserId != Guid.Empty && evResult.Amount > 0)
                    {
                        await _ledgerService.CreditAsync(
                            evResult.UserId, evResult.Currency, evResult.Amount,
                            "SWAPPED_ONRAMP", evResult.Reference, "Swapped.com Crypto On-Ramp");

                        await _paymentService.RecordCaptureCompletedAsync(evResult.OrderId, evResult.Reference);
                    }
                    break;

                case SwappedLedgerAction.Debit:
                    if (evResult.UserId != Guid.Empty && evResult.Amount > 0)
                    {
                        var debited = await _ledgerService.DebitAsync(
                            evResult.UserId, evResult.Currency, evResult.Amount,
                            "SWAPPED_OFFRAMP", evResult.Reference, "Swapped.com Crypto Off-Ramp");
                        if (!debited)
                        {
                            _logger?.LogCritical(
                                "Swapped off-ramp/reversal debit could not be applied (insufficient balance or duplicate) for User {UserId}, Ref {Ref}, Amount {Amount} {Currency}",
                                evResult.UserId, evResult.Reference, evResult.Amount, evResult.Currency);
                            if (_auditLogRepository is not null && _unitOfWork is not null)
                            {
                                await _auditLogRepository.AddAsync(new WalletApp.Domain.Entities.AuditLog
                                {
                                    UserId = evResult.UserId,
                                    Action = "SWAPPED_OFFRAMP_DEBIT_UNAPPLIED",
                                    ResourceType = "Ledger",
                                    ResourceId = evResult.Reference,
                                    Metadata = $"Swapped off-ramp/reversal debit of {evResult.Amount} {evResult.Currency} could not be applied.",
                                    Severity = "CRITICAL",
                                    CreatedAt = DateTime.UtcNow
                                });
                                await _unitOfWork.SaveChangesAsync();
                            }
                        }
                    }
                    break;

                case SwappedLedgerAction.Fail:
                    await _paymentService.RecordCaptureFailedAsync(evResult.OrderId, evResult.FailureReason);
                    break;
            }

            return Ok();
        }
    }
}
