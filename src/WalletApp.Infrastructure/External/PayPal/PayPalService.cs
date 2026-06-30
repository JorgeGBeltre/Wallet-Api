using System;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;

namespace WalletApp.Infrastructure.External.PayPal
{
    public class PayPalService : IPayPalService
    {
        private const string TokenCacheKey = "PayPal:AccessToken";

        private readonly HttpClient _httpClient;
        private readonly IMemoryCache _cache;
        private readonly ILogger<PayPalService> _logger;
        private readonly string _clientId;
        private readonly string _clientSecret;
        private readonly string _baseUrl;
        private readonly string _webhookId;

        public PayPalService(HttpClient httpClient, IConfiguration config, IMemoryCache cache, ILogger<PayPalService> logger)
        {
            _httpClient = httpClient;
            _cache = cache;
            _logger = logger;
            _clientId = config["PayPal:ClientId"] ?? "";
            _clientSecret = config["PayPal:ClientSecret"] ?? "";
            _webhookId = config["PayPal:WebhookId"] ?? "";
            // Sandbox for testing, change to live for production:
            _baseUrl = config["PayPal:IsSandbox"] == "true"
                ? "https://api-m.sandbox.paypal.com"
                : "https://api-m.paypal.com";
        }

        private async Task<string> GetAccessTokenAsync()
        {
            // PayPal tokens are valid for ~9h; reuse the cached one until it nears expiry
            // instead of requesting a fresh token on every API call.
            if (_cache.TryGetValue(TokenCacheKey, out string? cached) && !string.IsNullOrEmpty(cached))
                return cached;

            var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_clientId}:{_clientSecret}"));
            var request = new HttpRequestMessage(HttpMethod.Post, $"{_baseUrl}/v1/oauth2/token");
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);
            request.Content = new StringContent("grant_type=client_credentials", Encoding.UTF8, "application/x-www-form-urlencoded");

            var response = await _httpClient.SendAsync(request);
            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var token = root.GetProperty("access_token").GetString() ?? "";

            // Cache until shortly before the token expires (60s safety margin).
            var expiresIn = root.TryGetProperty("expires_in", out var exp) ? exp.GetInt32() : 300;
            var ttl = TimeSpan.FromSeconds(Math.Max(30, expiresIn - 60));
            _cache.Set(TokenCacheKey, token, ttl);

            return token;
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
            // Idempotency key: the resilience handler retries failed requests, so a stable id
            // prevents a lost response from creating duplicate orders. Stays constant across retries.
            httpRequest.Headers.Add("PayPal-Request-Id", Guid.NewGuid().ToString("N"));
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
            // Idempotency key derived from the order id: a retried capture (resilience handler
            // or a double client tap) returns the original capture instead of charging twice.
            httpRequest.Headers.Add("PayPal-Request-Id", $"cap-{request.OrderId}");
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

        public async Task<bool> VerifyWebhookSignatureAsync(PayPalWebhookHeaders headers, string rawBody)
        {
            // Fail closed: without a configured webhook id we cannot verify, so reject.
            if (string.IsNullOrWhiteSpace(_webhookId))
            {
                _logger.LogError("PayPal:WebhookId is not configured; rejecting unverifiable webhook.");
                return false;
            }

            if (string.IsNullOrWhiteSpace(headers.TransmissionId) ||
                string.IsNullOrWhiteSpace(headers.TransmissionSig) ||
                string.IsNullOrWhiteSpace(headers.CertUrl) ||
                string.IsNullOrWhiteSpace(rawBody))
            {
                _logger.LogWarning("PayPal webhook rejected: missing transmission headers or body.");
                return false;
            }

            try
            {
                var accessToken = await GetAccessTokenAsync();

                // Build the verify payload. webhook_event must be the EXACT bytes PayPal sent —
                // WriteRawValue injects the raw JSON verbatim so the signature check is not broken
                // by re-serialization.
                using var stream = new MemoryStream();
                using (var writer = new Utf8JsonWriter(stream))
                {
                    writer.WriteStartObject();
                    writer.WriteString("auth_algo", headers.AuthAlgo);
                    writer.WriteString("cert_url", headers.CertUrl);
                    writer.WriteString("transmission_id", headers.TransmissionId);
                    writer.WriteString("transmission_sig", headers.TransmissionSig);
                    writer.WriteString("transmission_time", headers.TransmissionTime);
                    writer.WriteString("webhook_id", _webhookId);
                    writer.WritePropertyName("webhook_event");
                    writer.WriteRawValue(rawBody);
                    writer.WriteEndObject();
                }

                var httpRequest = new HttpRequestMessage(
                    HttpMethod.Post, $"{_baseUrl}/v1/notifications/verify-webhook-signature");
                httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
                httpRequest.Content = new ByteArrayContent(stream.ToArray());
                httpRequest.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");

                var response = await _httpClient.SendAsync(httpRequest);
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning(
                        "PayPal verify-webhook-signature returned {Status}; rejecting webhook.",
                        (int)response.StatusCode);
                    return false;
                }

                var json = await response.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(json);
                var status = doc.RootElement.TryGetProperty("verification_status", out var s)
                    ? s.GetString()
                    : null;

                return string.Equals(status, "SUCCESS", StringComparison.Ordinal);
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(ex, "PayPal webhook rejected: malformed event body.");
                return false;
            }
        }
    }
}
