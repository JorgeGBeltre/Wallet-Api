using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using WalletApp.API.Extensions;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;

namespace WalletApp.API.Controllers
{
    [ApiController]
    [Route("api/v1/[controller]")]
    public class PayPalController : ControllerBase
    {
        private readonly IPayPalService _payPalService;
        private readonly IWebhookSignatureValidator _signatureValidator;
        private readonly ILedgerService _ledgerService;

        public PayPalController(
            IPayPalService payPalService,
            IWebhookSignatureValidator signatureValidator,
            ILedgerService ledgerService)
        {
            _payPalService = payPalService;
            _signatureValidator = signatureValidator;
            _ledgerService = ledgerService;
        }

        private Guid CurrentUserId => Guid.Parse(User.FindFirstValue("sub")!);

        /// <summary>
        /// Create a PayPal order and get the approval URL
        /// </summary>
        [Authorize]
        [HttpPost("create-order")]
        public async Task<IActionResult> CreateOrder([FromBody] PayPalCreateOrderRequest request)
        {
            try
            {
                var result = await _payPalService.CreateOrderAsync(request);
                return Ok(result);
            }
            catch (Exception ex)
            {
                return BadRequest(new { Message = ex.Message });
            }
        }

        /// <summary>
        /// Capture a PayPal order after user approval (completes the payment)
        /// </summary>
        [Authorize]
        [HttpPost("capture-order")]
        public async Task<IActionResult> CaptureOrder([FromBody] PayPalCaptureRequest request)
        {
            try
            {
                var result = await _payPalService.CaptureOrderAsync(request);
                if (!result.Success)
                    return BadRequest(new { Message = "Payment capture failed.", result.Status });

                // Credit the user's fiat balance. Idempotent on the PayPal capture id, so a
                // retried capture (or the webhook) never double-credits.
                await _ledgerService.CreditAsync(
                    CurrentUserId, result.Currency, result.Amount,
                    "PAYPAL_TOPUP", result.TransactionId, "PayPal top-up");

                return Ok(result);
            }
            catch (Exception ex)
            {
                return BadRequest(new { Message = ex.Message });
            }
        }

        /// <summary>
        /// PayPal webhook for IPN/Events. Verified via HMAC-SHA256 signature.
        /// </summary>
        [HttpPost("webhook")]
        [AllowAnonymous]
        public async Task<IActionResult> PayPalWebhook()
        {
            var rawBody = await Request.ReadRawBodyAsync();
            var signature = Request.Headers["X-PayPal-Signature"].ToString();

            if (!_signatureValidator.IsValid("PayPal", rawBody, signature))
                return Unauthorized();

            // TODO: deserialize rawBody and process PayPal events.
            return Ok();
        }
    }
}
