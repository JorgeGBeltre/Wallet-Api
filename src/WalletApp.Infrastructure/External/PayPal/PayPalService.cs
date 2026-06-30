using System;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;

namespace WalletApp.Infrastructure.External.PayPal
{
    public class PayPalService : IPayPalService
    {
        private readonly HttpClient _httpClient;
        private readonly string _clientId;
        private readonly string _clientSecret;
        private readonly string _baseUrl;

        public PayPalService(HttpClient httpClient, IConfiguration config)
        {
            _httpClient = httpClient;
            _clientId = config["PayPal:ClientId"] ?? "";
            _clientSecret = config["PayPal:ClientSecret"] ?? "";
            // Sandbox for testing, change to live for production:
            _baseUrl = config["PayPal:IsSandbox"] == "true"
                ? "https://api-m.sandbox.paypal.com"
                : "https://api-m.paypal.com";
        }

        private async Task<string> GetAccessTokenAsync()
        {
            var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_clientId}:{_clientSecret}"));
            var request = new HttpRequestMessage(HttpMethod.Post, $"{_baseUrl}/v1/oauth2/token");
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);
            request.Content = new StringContent("grant_type=client_credentials", Encoding.UTF8, "application/x-www-form-urlencoded");

            var response = await _httpClient.SendAsync(request);
            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync();
            var doc = JsonDocument.Parse(json);
            return doc.RootElement.GetProperty("access_token").GetString() ?? "";
        }

        public async Task<PayPalOrderResponse> CreateOrderAsync(Guid userId, PayPalCreateOrderRequest request)
        {
            var accessToken = await GetAccessTokenAsync();

            var payload = new
            {
                intent = "CAPTURE",
                purchase_units = new[]
                {
                    new
                    {
                        description = request.Description,
                        // Attribute the order to the user so the capture webhook (which has no
                        // auth context) can credit the right ledger. PayPal echoes custom_id
                        // back on the capture resource.
                        custom_id = userId.ToString(),
                        amount = new
                        {
                            currency_code = request.Currency,
                            value = request.Amount.ToString("F2", CultureInfo.InvariantCulture)
                        }
                    }
                },
                application_context = new
                {
                    return_url = request.ReturnUrl,
                    cancel_url = request.CancelUrl
                }
            };

            var httpRequest = new HttpRequestMessage(HttpMethod.Post, $"{_baseUrl}/v2/checkout/orders");
            httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            httpRequest.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

            var response = await _httpClient.SendAsync(httpRequest);
            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync();
            var doc = JsonDocument.Parse(json);
            var orderId = doc.RootElement.GetProperty("id").GetString() ?? "";
            var approvalUrl = "";

            if (doc.RootElement.TryGetProperty("links", out var links))
            {
                foreach (var link in links.EnumerateArray())
                {
                    if (link.GetProperty("rel").GetString() == "approve")
                    {
                        approvalUrl = link.GetProperty("href").GetString() ?? "";
                        break;
                    }
                }
            }

            return new PayPalOrderResponse
            {
                OrderId = orderId,
                ApprovalUrl = approvalUrl,
                Status = doc.RootElement.GetProperty("status").GetString() ?? ""
            };
        }

        public async Task<PayPalCaptureResponse> CaptureOrderAsync(PayPalCaptureRequest request)
        {
            var accessToken = await GetAccessTokenAsync();

            var httpRequest = new HttpRequestMessage(HttpMethod.Post, $"{_baseUrl}/v2/checkout/orders/{request.OrderId}/capture");
            httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            httpRequest.Content = new StringContent("{}", Encoding.UTF8, "application/json");

            var response = await _httpClient.SendAsync(httpRequest);
            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync();
            var doc = JsonDocument.Parse(json);

            var captureUnit = doc.RootElement
                .GetProperty("purchase_units")[0]
                .GetProperty("payments")
                .GetProperty("captures")[0];

            var amount = decimal.Parse(
                captureUnit.GetProperty("amount").GetProperty("value").GetString() ?? "0",
                CultureInfo.InvariantCulture);
            var currency = captureUnit.GetProperty("amount").GetProperty("currency_code").GetString() ?? "USD";
            var txId = captureUnit.GetProperty("id").GetString() ?? "";
            var status = captureUnit.GetProperty("status").GetString() ?? "";

            return new PayPalCaptureResponse
            {
                Success = status == "COMPLETED",
                TransactionId = txId,
                Amount = amount,
                Currency = currency,
                Status = status
            };
        }

        public PayPalCaptureEvent? ParseCaptureCompletedEvent(string rawBody)
        {
            if (string.IsNullOrWhiteSpace(rawBody))
                return null;

            try
            {
                using var doc = JsonDocument.Parse(rawBody);
                var root = doc.RootElement;

                if (!root.TryGetProperty("event_type", out var eventType) ||
                    eventType.GetString() != "PAYMENT.CAPTURE.COMPLETED")
                    return null;

                if (!root.TryGetProperty("resource", out var resource))
                    return null;

                var captureId = resource.TryGetProperty("id", out var idEl) ? idEl.GetString() : null;
                if (string.IsNullOrWhiteSpace(captureId))
                    return null;

                if (!resource.TryGetProperty("custom_id", out var customEl) ||
                    !Guid.TryParse(customEl.GetString(), out var userId) ||
                    userId == Guid.Empty)
                    return null;

                decimal amount = 0m;
                var currency = "USD";
                if (resource.TryGetProperty("amount", out var amt))
                {
                    if (amt.TryGetProperty("value", out var valueEl) &&
                        decimal.TryParse(valueEl.GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed))
                        amount = parsed;
                    if (amt.TryGetProperty("currency_code", out var currencyEl))
                        currency = currencyEl.GetString() ?? "USD";
                }

                if (amount <= 0m)
                    return null;

                return new PayPalCaptureEvent
                {
                    CaptureId = captureId,
                    UserId = userId,
                    Amount = amount,
                    Currency = currency
                };
            }
            catch (JsonException)
            {
                // Malformed body — treat as nothing to process (signature already validated upstream).
                return null;
            }
        }
    }
}
