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
        private readonly ILedgerService _ledgerService;

        public PayPalController(
            IPayPalService payPalService,
            ILedgerService ledgerService)
        {
            _payPalService = payPalService;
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
                var result = await _payPalService.CreateOrderAsync(CurrentUserId, request);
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
        /// PayPal webhook for payment events. Authenticity is verified with PayPal's
        /// certificate-based scheme via verify-webhook-signature (not a shared-secret HMAC).
        /// </summary>
        [HttpPost("webhook")]
        [AllowAnonymous]
        public async Task<IActionResult> PayPalWebhook()
        {
            var rawBody = await Request.ReadRawBodyAsync();

            var headers = new PayPalWebhookHeaders(
                AuthAlgo: Request.Headers["PAYPAL-AUTH-ALGO"].ToString(),
                CertUrl: Request.Headers["PAYPAL-CERT-URL"].ToString(),
                TransmissionId: Request.Headers["PAYPAL-TRANSMISSION-ID"].ToString(),
                TransmissionSig: Request.Headers["PAYPAL-TRANSMISSION-SIG"].ToString(),
                TransmissionTime: Request.Headers["PAYPAL-TRANSMISSION-TIME"].ToString());

            if (!await _payPalService.VerifyWebhookSignatureAsync(headers, rawBody))
                return Unauthorized();

            // Credit the user's fiat ledger server-side. This is the source of truth that
            // prevents client-only fraud: even if the app never calls capture-order, the
            // payment is recorded here. Idempotent on the capture id, so it never
            // double-credits alongside the capture-order endpoint.
            var captureEvent = _payPalService.ParseCaptureCompletedEvent(rawBody);
            if (captureEvent is not null)
            {
                await _ledgerService.CreditAsync(
                    captureEvent.UserId, captureEvent.Currency, captureEvent.Amount,
                    "PAYPAL_TOPUP", captureEvent.CaptureId, "PayPal top-up (webhook)");
            }

            // Always 200 for understood requests so PayPal stops retrying the delivery.
            return Ok();
        }
    }
}
