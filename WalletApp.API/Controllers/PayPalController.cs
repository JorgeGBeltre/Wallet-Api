using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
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
        private readonly IPaymentService _paymentService;

        public PayPalController(
            IPayPalService payPalService,
            ILedgerService ledgerService,
            IPaymentService paymentService)
        {
            _payPalService = payPalService;
            _ledgerService = ledgerService;
            _paymentService = paymentService;
        }

        private Guid CurrentUserId => Guid.Parse(User.FindFirstValue("sub")!);

        /// <summary>
        /// Create a PayPal order and get the approval URL
        /// </summary>
        [Authorize]
        [HttpPost("create-order")]
        [EnableRateLimiting("auth")]
        public async Task<IActionResult> CreateOrder([FromBody] PayPalCreateOrderRequest request)
        {
            try
            {
                var result = await _payPalService.CreateOrderAsync(CurrentUserId, request);

                // Record the order for reconciliation (lifecycle tracked from here to capture).
                await _paymentService.RecordOrderCreatedAsync(
                    CurrentUserId, "PayPal", result.OrderId, request.Amount, request.Currency);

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
        [EnableRateLimiting("auth")]
        public async Task<IActionResult> CaptureOrder([FromBody] PayPalCaptureRequest request)
        {
            try
            {
                if (request is null || string.IsNullOrWhiteSpace(request.OrderId))
                {
                    return BadRequest(new { Message = "OrderId is required." });
                }

                // Verify that the payment order was initiated by the authenticated user (prevents IDOR / fund theft)
                var payment = await _paymentService.GetByOrderIdAsync(request.OrderId);
                if (payment is null)
                {
                    return NotFound(new { Message = "Payment order not found." });
                }

                if (payment.UserId != CurrentUserId)
                {
                    return Forbid();
                }

                if (payment.Status == Domain.Entities.PaymentStatus.Completed)
                {
                    return BadRequest(new { Message = "Payment order has already been captured and completed." });
                }

                var result = await _payPalService.CaptureOrderAsync(request);
                if (!result.Success)
                {
                    await _paymentService.RecordCaptureFailedAsync(request.OrderId, result.Issue ?? result.Status);

                    // These issues are recoverable by having the buyer re-approve in PayPal.
                    var restart = result.Issue is "INSTRUMENT_DECLINED" or "PAYER_ACTION_REQUIRED";
                    return BadRequest(new
                    {
                        Message = restart
                            ? "Payment was declined. Please restart the PayPal approval and try again."
                            : "Payment capture failed.",
                        result.Status,
                        result.Issue,
                        Restart = restart
                    });
                }

                // Credit the user's fiat balance. Idempotent on the PayPal capture id, so a
                // retried capture (or the webhook) never double-credits.
                await _ledgerService.CreditAsync(
                    CurrentUserId, result.Currency, result.Amount,
                    "PAYPAL_TOPUP", result.TransactionId, "PayPal top-up");

                // Finalize the reconciliation record for this order.
                await _paymentService.RecordCaptureCompletedAsync(request.OrderId, result.TransactionId);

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

            // Apply the event to the user's fiat ledger server-side — the source of truth that
            // prevents client-only fraud. A completed capture credits; a refund or reversal
            // debits. Idempotent on the resource id, so it never double-applies alongside the
            // capture-order endpoint or a redelivered webhook.
            var paymentEvent = _payPalService.ParsePaymentEvent(rawBody);
            if (paymentEvent is not null)
            {
                if (paymentEvent.Action == PayPalLedgerAction.Credit)
                {
                    await _ledgerService.CreditAsync(
                        paymentEvent.UserId, paymentEvent.Currency, paymentEvent.Amount,
                        paymentEvent.EntryType, paymentEvent.Reference, paymentEvent.Description);
                }
                else
                {
                    await _ledgerService.DebitAsync(
                        paymentEvent.UserId, paymentEvent.Currency, paymentEvent.Amount,
                        paymentEvent.EntryType, paymentEvent.Reference, paymentEvent.Description);
                }
            }

            // Always 200 for understood requests so PayPal stops retrying the delivery.
            return Ok();
        }
    }
}
