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

        public SwappedController(
            ISwappedService swappedService,
            ILedgerService ledgerService,
            IPaymentService paymentService)
        {
            _swappedService = swappedService;
            _ledgerService = ledgerService;
            _paymentService = paymentService;
        }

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
                return BadRequest(new { Message = ex.Message });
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
                return BadRequest(new { Message = ex.Message });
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
                return BadRequest(new { Message = ex.Message });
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
                return BadRequest(new { Message = ex.Message });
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
                var response = await _swappedService.GetOrderStatusAsync(request.OrderId);
                return Ok(response);
            }
            catch (Exception ex)
            {
                return BadRequest(new { Message = ex.Message });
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
                return BadRequest(new { Message = ex.Message });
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
                        await _ledgerService.DebitAsync(
                            evResult.UserId, evResult.Currency, evResult.Amount,
                            "SWAPPED_OFFRAMP", evResult.Reference, "Swapped.com Crypto Off-Ramp");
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
