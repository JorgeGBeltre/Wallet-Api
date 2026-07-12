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
    public class StripeController : ControllerBase
    {
        private readonly IStripeService _stripeService;
        private readonly ILedgerService _ledgerService;
        private readonly IPaymentService _paymentService;

        public StripeController(
            IStripeService stripeService,
            ILedgerService ledgerService,
            IPaymentService paymentService)
        {
            _stripeService = stripeService;
            _ledgerService = ledgerService;
            _paymentService = paymentService;
        }

        private Guid CurrentUserId => Guid.Parse(User.FindFirstValue("sub")!);

        /// <summary>
        /// Creates a Stripe Payment Intent and records the created order in the database.
        /// </summary>
        [Authorize]
        [HttpPost("create-payment-intent")]
        [EnableRateLimiting("auth")]
        public async Task<IActionResult> CreatePaymentIntent([FromBody] StripeCreatePaymentIntentRequest request)
        {
            try
            {
                var response = await _stripeService.CreatePaymentIntentAsync(CurrentUserId, request);

                // Record the order for reconciliation (lifecycle tracked from here to webhook capture).
                await _paymentService.RecordOrderCreatedAsync(
                    CurrentUserId, "Stripe", response.PaymentIntentId, request.Amount, request.Currency);

                return Ok(response);
            }
            catch (Exception ex)
            {
                return BadRequest(new { Message = ex.Message });
            }
        }

        /// <summary>
        /// Stripe webhook endpoint. Processes the payment event asynchronously.
        /// </summary>
        [HttpPost("webhook")]
        [AllowAnonymous]
        public async Task<IActionResult> StripeWebhook()
        {
            try
            {
                var rawBody = await Request.ReadRawBodyAsync();
                var stripeSignature = Request.Headers["Stripe-Signature"].ToString();

                if (string.IsNullOrEmpty(stripeSignature))
                    return BadRequest(new { Message = "Missing Stripe-Signature header" });

                var evResult = await _stripeService.ProcessWebhookAsync(rawBody, stripeSignature);
                if (evResult is null)
                    return BadRequest(new { Message = "Invalid event or signature verification failed" });

                if (evResult.Action == StripeLedgerAction.Credit)
                {
                    // Credit user's balance. Idempotent based on the unique transaction/reference ID
                    await _ledgerService.CreditAsync(
                        evResult.UserId, evResult.Currency, evResult.Amount,
                        "STRIPE_TOPUP", evResult.Reference, "Stripe top-up");

                    // Complete the payment tracking record
                    await _paymentService.RecordCaptureCompletedAsync(evResult.SessionId, evResult.Reference);
                }
                else if (evResult.Action == StripeLedgerAction.Debit)
                {
                    // Debit user's balance on refund/reversal
                    await _ledgerService.DebitAsync(
                        evResult.UserId, evResult.Currency, evResult.Amount,
                        "STRIPE_REFUND", evResult.Reference, "Stripe refund");
                }

                return Ok();
            }
            catch (Exception ex)
            {
                return BadRequest(new { Message = ex.Message });
            }
        }
    }
}
