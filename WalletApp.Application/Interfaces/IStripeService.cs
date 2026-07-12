using System;
using System.Threading.Tasks;
using WalletApp.Application.DTOs;

namespace WalletApp.Application.Interfaces
{
    public interface IStripeService
    {
        /// <summary>
        /// Creates a Stripe Payment Intent and returns the Client Secret and Payment Intent ID.
        /// </summary>
        Task<StripePaymentIntentResponse> CreatePaymentIntentAsync(Guid userId, StripeCreatePaymentIntentRequest request);

        /// <summary>
        /// Validates a raw Stripe webhook signature and processes supported events (payment_intent.succeeded, charge.refunded).
        /// </summary>
        Task<StripeWebhookEventResponse?> ProcessWebhookAsync(string json, string stripeSignature);
    }
}
