using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Stripe;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;

namespace WalletApp.Infrastructure.External.Stripe
{
    public class StripeService : IStripeService
    {
        private const string TestBypassSignature = "bypass_signature_for_testing";

        private readonly string _webhookSecret;
        private readonly ILogger<StripeService> _logger;
        private readonly bool _allowSignatureBypass;

        public StripeService(
            IConfiguration config,
            ILogger<StripeService> logger,
            Microsoft.Extensions.Hosting.IHostEnvironment? hostEnv = null)
        {
            var apiKey = config["Stripe:SecretKey"] ?? "";
            StripeConfiguration.ApiKey = apiKey;
            _webhookSecret = config["Stripe:WebhookSecret"] ?? "";
            _logger = logger;

            // The signature bypass is strictly a test-only affordance (unit tests with null hostEnv
            // or IntegrationTests running in the "Testing" environment). Never active in Development,
            // Staging, or Production.
            _allowSignatureBypass = hostEnv is null ||
                string.Equals(hostEnv.EnvironmentName, "Testing", StringComparison.OrdinalIgnoreCase);
        }

        public async Task<StripePaymentIntentResponse> CreatePaymentIntentAsync(Guid userId, StripeCreatePaymentIntentRequest request)
        {
            var options = new PaymentIntentCreateOptions
            {
                Amount = ToStripeAmount(request.Amount, request.Currency),
                Currency = request.Currency.ToLower(),
                PaymentMethodTypes = new List<string> { "card" },
                Description = request.Description,
                Metadata = new Dictionary<string, string>
                {
                    { "UserId", userId.ToString() }
                }
            };

            var service = new PaymentIntentService();
            var paymentIntent = await service.CreateAsync(options);

            return new StripePaymentIntentResponse
            {
                PaymentIntentId = paymentIntent.Id,
                ClientSecret = paymentIntent.ClientSecret
            };
        }

        public async Task<StripeWebhookEventResponse?> ProcessWebhookAsync(string json, string stripeSignature)
        {
            await Task.CompletedTask;

            // ── Verify the signature FIRST. A failure here is distinct from a "verified but
            //    unhandled" event: it must surface as a 4xx, so we throw rather than return null.
            Event stripeEvent;
            try
            {
                if (_allowSignatureBypass && stripeSignature == TestBypassSignature)
                {
                    stripeEvent = EventUtility.ParseEvent(json);
                }
                else
                {
                    stripeEvent = EventUtility.ConstructEvent(json, stripeSignature, _webhookSecret);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Stripe webhook signature verification failed.");
                throw new StripeSignatureVerificationException("Stripe webhook signature verification failed.", ex);
            }

            if (stripeEvent.Type == "payment_intent.succeeded")
            {
                var paymentIntent = stripeEvent.Data.Object as PaymentIntent;
                if (paymentIntent != null && Guid.TryParse(paymentIntent.Metadata.GetValueOrDefault("UserId"), out var userId))
                {
                    var amount = FromStripeAmount(paymentIntent.AmountReceived, paymentIntent.Currency);
                    return new StripeWebhookEventResponse
                    {
                        EventType = stripeEvent.Type,
                        UserId = userId,
                        Amount = amount,
                        Currency = paymentIntent.Currency.ToUpper(),
                        SessionId = paymentIntent.Id, // SessionId acts as the original order reference in our Payment database table
                        PaymentIntentId = paymentIntent.Id,
                        Reference = paymentIntent.Id,
                        Action = StripeLedgerAction.Credit
                    };
                }
            }
            else if (stripeEvent.Type == "payment_intent.payment_failed")
            {
                var paymentIntent = stripeEvent.Data.Object as PaymentIntent;
                if (paymentIntent != null && Guid.TryParse(paymentIntent.Metadata.GetValueOrDefault("UserId"), out var userId))
                {
                    return new StripeWebhookEventResponse
                    {
                        EventType = stripeEvent.Type,
                        UserId = userId,
                        Currency = paymentIntent.Currency?.ToUpper() ?? "USD",
                        SessionId = paymentIntent.Id, // original order reference in our Payment table
                        PaymentIntentId = paymentIntent.Id,
                        Reference = paymentIntent.Id,
                        FailureReason = paymentIntent.LastPaymentError?.Message,
                        Action = StripeLedgerAction.Fail
                    };
                }
            }
            else if (stripeEvent.Type == "charge.refunded")
            {
                var charge = stripeEvent.Data.Object as Charge;
                if (charge != null && Guid.TryParse(charge.Metadata.GetValueOrDefault("UserId"), out var userId))
                {
                    var amount = FromStripeAmount(charge.AmountRefunded, charge.Currency);

                    string refundId = charge.Id;
                    if (charge.Refunds?.Data != null && charge.Refunds.Data.Count > 0)
                    {
                        refundId = charge.Refunds.Data[0].Id;
                    }

                    return new StripeWebhookEventResponse
                    {
                        EventType = stripeEvent.Type,
                        UserId = userId,
                        Amount = amount,
                        Currency = charge.Currency.ToUpper(),
                        SessionId = charge.PaymentIntentId ?? string.Empty,
                        PaymentIntentId = charge.PaymentIntentId ?? string.Empty,
                        Reference = refundId,
                        Action = StripeLedgerAction.Debit
                    };
                }
            }

            // Verified, but not an event we act on (e.g. payment_intent.created) — the controller
            // acks these with 200 so Stripe stops retrying.
            return null;
        }

        private static long ToStripeAmount(decimal amount, string currency)
        {
            var cur = currency.ToUpperInvariant();
            if (cur is "JPY" or "KRW" or "CLP" or "VND")
                return (long)Math.Round(amount);
            return (long)Math.Round(amount * 100);
        }

        private static decimal FromStripeAmount(long amount, string currency)
        {
            var cur = currency.ToUpperInvariant();
            if (cur is "JPY" or "KRW" or "CLP" or "VND")
                return amount;
            return amount / 100.0m;
        }
    }
}
