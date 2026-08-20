using System;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using WalletApp.Application.DTOs;

namespace WalletApp.Application.Interfaces
{
    public interface ISwappedService
    {
        /// <summary>
        /// Generates a signed On-ramp widget URL for the user to buy crypto.
        /// </summary>
        Task<SwappedWidgetUrlResponse> GetOnrampWidgetUrlAsync(Guid userId, string? userEmail, SwappedGetWidgetUrlRequest request);

        /// <summary>
        /// Generates a signed Off-ramp widget URL for the user to sell crypto.
        /// </summary>
        Task<SwappedWidgetUrlResponse> GetOfframpWidgetUrlAsync(Guid userId, string? userEmail, SwappedGetOfframpWidgetUrlRequest request);

        /// <summary>
        /// Retrieves live pricing, fees, and conversion calculations from Swapped API.
        /// </summary>
        Task<SwappedPricingResponse> GetPricingAsync(SwappedPricingRequest request);

        /// <summary>
        /// Gets available payment methods for the given region / country code.
        /// </summary>
        Task<JsonNode?> GetPaymentMethodsAsync(string? region);

        /// <summary>
        /// Retrieves the latest status of an order from Swapped API.
        /// </summary>
        Task<SwappedOrderStatusResponse> GetOrderStatusAsync(string orderId);

        /// <summary>
        /// Verifies the HMAC-SHA256 signature and processes webhook event payloads.
        /// </summary>
        Task<SwappedWebhookEventResponse?> ProcessWebhookAsync(string rawBody, string signatureHeader);
    }
}
