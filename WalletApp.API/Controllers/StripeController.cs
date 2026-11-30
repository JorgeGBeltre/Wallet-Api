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
        private readonly IHostEnvironment? _env;
        private readonly ILogger<StripeController>? _logger;
        private readonly WalletApp.Domain.Interfaces.IAuditLogRepository? _auditLogRepository;
        private readonly WalletApp.Domain.Interfaces.IUnitOfWork? _unitOfWork;

        public StripeController(
            IStripeService stripeService,
            ILedgerService ledgerService,
            IPaymentService paymentService,
            IHostEnvironment? env = null,
            ILogger<StripeController>? logger = null,
            WalletApp.Domain.Interfaces.IAuditLogRepository? auditLogRepository = null,
            WalletApp.Domain.Interfaces.IUnitOfWork? unitOfWork = null)
        {
            _stripeService = stripeService;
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
                return BadRequest(new { Message = SafeErrorMessage(ex, "Unable to initialize Stripe payment.") });
            }
        }

        /// <summary>
        /// Stripe webhook endpoint. Processes the payment event asynchronously.
        /// </summary>
        [HttpPost("webhook")]
        [AllowAnonymous]
        public async Task<IActionResult> StripeWebhook()
        {
            var rawBody = await Request.ReadRawBodyAsync();
            var stripeSignature = Request.Headers["Stripe-Signature"].ToString();

            if (string.IsNullOrEmpty(stripeSignature))
                return BadRequest(new { Message = "Missing Stripe-Signature header" });

            StripeWebhookEventResponse? evResult;
            try
            {
                evResult = await _stripeService.ProcessWebhookAsync(rawBody, stripeSignature);
            }
            catch (StripeSignatureVerificationException)
            {
                // Reject unverified payloads with a 4xx so the failure surfaces in Stripe's dashboard.
                return BadRequest(new { Message = "Signature verification failed" });
            }

            // Verified event we don't act on (e.g. payment_intent.created) — ack so Stripe stops retrying.
            if (evResult is null)
                return Ok();

            switch (evResult.Action)
            {
                case StripeLedgerAction.Credit:
                    // Credit user's balance. Idempotent based on the unique transaction/reference ID.
                    await _ledgerService.CreditAsync(
                        evResult.UserId, evResult.Currency, evResult.Amount,
                        "STRIPE_TOPUP", evResult.Reference, "Stripe top-up");

                    // Complete the payment tracking record.
                    await _paymentService.RecordCaptureCompletedAsync(evResult.SessionId, evResult.Reference);
                    break;

                case StripeLedgerAction.Debit:
                    // Debit user's balance on refund/reversal. Resolve UserId from the tracked Payment order
                    // when Stripe's Charge object does not inherit PaymentIntent.Metadata["UserId"].
                    var refundUserId = evResult.UserId;
                    if (refundUserId == Guid.Empty && !string.IsNullOrWhiteSpace(evResult.PaymentIntentId))
                    {
                        var trackedOrder = await _paymentService.GetByOrderIdAsync(evResult.PaymentIntentId);
                        if (trackedOrder is not null)
                            refundUserId = trackedOrder.UserId;
                    }

                    if (refundUserId == Guid.Empty || evResult.Amount <= 0m)
                        break;

                    var debited = await _ledgerService.DebitAsync(
                        refundUserId, evResult.Currency, evResult.Amount,
                        "STRIPE_REFUND", evResult.Reference, "Stripe refund");
                    if (!debited)
                    {
                        _logger?.LogCritical(
                            "Stripe refund debit could not be applied (insufficient balance or duplicate) for User {UserId}, Ref {Ref}, Amount {Amount} {Currency}",
                            refundUserId, evResult.Reference, evResult.Amount, evResult.Currency);
                        var auditRepo = _auditLogRepository ?? HttpContext?.RequestServices?.GetService<WalletApp.Domain.Interfaces.IAuditLogRepository>();
                        var uow = _unitOfWork ?? HttpContext?.RequestServices?.GetService<WalletApp.Domain.Interfaces.IUnitOfWork>();
                        if (auditRepo is not null && uow is not null)
                        {
                            await auditRepo.AddAsync(new WalletApp.Domain.Entities.AuditLog
                            {
                                UserId = refundUserId,
                                Action = "STRIPE_REFUND_DEBIT_UNAPPLIED",
                                ResourceType = "Ledger",
                                ResourceId = evResult.Reference,
                                Metadata = $"Refund/chargeback debit of {evResult.Amount} {evResult.Currency} could not be applied.",
                                Severity = "CRITICAL",
                                CreatedAt = DateTime.UtcNow
                            });
                            await uow.SaveChangesAsync();
                        }
                    }
                    break;

                case StripeLedgerAction.Fail:
                    // Mark the tracked order failed so it doesn't sit in "Created" forever.
                    await _paymentService.RecordCaptureFailedAsync(evResult.SessionId, evResult.FailureReason);
                    break;
            }

            // A genuine processing error (e.g. DB down) propagates and yields a 5xx, which is
            // correct: Stripe will retry the delivery until it succeeds.
            return Ok();
        }
    }
}
