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
        private readonly string[] _allowedOrigins;

        public PayPalService(HttpClient httpClient, IConfiguration config, IMemoryCache cache, ILogger<PayPalService> logger)
        {
            _httpClient = httpClient;
            _cache = cache;
            _logger = logger;
            _clientId = config["PayPal:ClientId"] ?? "";
            _clientSecret = config["PayPal:ClientSecret"] ?? "";
            _webhookId = config["PayPal:WebhookId"] ?? "";
            _allowedOrigins = config.GetSection("AllowedOrigins").Get<string[]>() ?? new[] { "https://app.walletapp.com" };
            // Sandbox for testing, change to live for production:
            _baseUrl = config["PayPal:IsSandbox"] == "true"
                ? "https://api-m.sandbox.paypal.com"
                : "https://api-m.paypal.com";
        }

        private void ValidateCallbackUrl(string? rawUrl, string paramName)
        {
            if (string.IsNullOrWhiteSpace(rawUrl) || !Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out var uri))
                throw new ArgumentException($"{paramName} must be a valid absolute URI.", paramName);

            if (string.Equals(uri.Scheme, "wandroid", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(uri.Host, "paypal", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                var origin = $"{uri.Scheme}://{uri.Authority}";
                foreach (var allowed in _allowedOrigins)
                {
                    if (string.Equals(allowed.TrimEnd('/'), origin, StringComparison.OrdinalIgnoreCase))
                        return;
                }
            }

            throw new ArgumentException($"{paramName} uses an untrusted redirect origin.", paramName);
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
            if (request is null)
                throw new ArgumentNullException(nameof(request));
            if (request.Amount <= 0m || request.Amount > 100_000m)
                throw new ArgumentException("PayPal order amount must be between 0.01 and 100,000.", nameof(request));
            if (string.IsNullOrWhiteSpace(request.Currency))
                throw new ArgumentException("Currency is required.", nameof(request));

            ValidateCallbackUrl(request.ReturnUrl, nameof(request.ReturnUrl));
            ValidateCallbackUrl(request.CancelUrl, nameof(request.CancelUrl));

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
                            value = PayPalCurrency.Format(request.Amount, request.Currency)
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
            if (request is null || string.IsNullOrWhiteSpace(request.OrderId))
                throw new ArgumentException("OrderId is required.", nameof(request));

            var accessToken = await GetAccessTokenAsync();
            var safeOrderId = Uri.EscapeDataString(request.OrderId.Trim());

            var httpRequest = new HttpRequestMessage(HttpMethod.Post, $"{_baseUrl}/v2/checkout/orders/{safeOrderId}/capture");
            httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            // Idempotency key derived from the order id: a retried capture (resilience handler
            // or a double client tap) returns the original capture instead of charging twice.
            httpRequest.Headers.Add("PayPal-Request-Id", $"cap-{request.OrderId}");
            httpRequest.Content = new StringContent("{}", Encoding.UTF8, "application/json");

            var response = await _httpClient.SendAsync(httpRequest);
            var json = await response.Content.ReadAsStringAsync();

            // A declined instrument (and other buyer-actionable problems) come back as 4xx —
            // surface the issue code so the client can restart the approval flow instead of
            // seeing an opaque error.
            if (!response.IsSuccessStatusCode)
            {
                string? name = null, issue = null;
                try
                {
                    using var errDoc = JsonDocument.Parse(json);
                    var err = errDoc.RootElement;
                    if (err.TryGetProperty("name", out var nameEl)) name = nameEl.GetString();
                    if (err.TryGetProperty("details", out var details) &&
                        details.ValueKind == JsonValueKind.Array && details.GetArrayLength() > 0 &&
                        details[0].TryGetProperty("issue", out var issueEl))
                        issue = issueEl.GetString();
                }
                catch (JsonException) { /* non-JSON error body */ }

                _logger.LogWarning(
                    "PayPal capture failed for order {OrderId}: {Status} {Name}/{Issue}",
                    request.OrderId, (int)response.StatusCode, name, issue);

                return new PayPalCaptureResponse
                {
                    Success = false,
                    Status = name ?? response.StatusCode.ToString(),
                    Issue = issue ?? name
                };
            }

            using var doc = JsonDocument.Parse(json);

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

        public PayPalPaymentEvent? ParsePaymentEvent(string rawBody)
        {
            if (string.IsNullOrWhiteSpace(rawBody))
                return null;

            try
            {
                using var doc = JsonDocument.Parse(rawBody);
                var root = doc.RootElement;

                if (!root.TryGetProperty("event_type", out var eventTypeEl))
                    return null;
                var eventType = eventTypeEl.GetString();

                // Map the event to a ledger action. Money in → credit; money out → debit.
                PayPalLedgerAction action;
                string entryType, description;
                switch (eventType)
                {
                    case "PAYMENT.CAPTURE.COMPLETED":
                        action = PayPalLedgerAction.Credit;
                        entryType = "PAYPAL_TOPUP";
                        description = "PayPal top-up (webhook)";
                        break;
                    case "PAYMENT.CAPTURE.REFUNDED":
                        action = PayPalLedgerAction.Debit;
                        entryType = "PAYPAL_REFUND";
                        description = "PayPal refund (webhook)";
                        break;
                    case "PAYMENT.CAPTURE.REVERSED":
                        action = PayPalLedgerAction.Debit;
                        entryType = "PAYPAL_REVERSAL";
                        description = "PayPal reversal (webhook)";
                        break;
                    default:
                        // Denied/pending/unrelated events move no money we track.
                        return null;
                }

                if (!root.TryGetProperty("resource", out var resource))
                    return null;

                // resource.id is the capture id (credit) or the refund id (debit); unique per
                // event → idempotent when used as the ledger reference.
                var reference = resource.TryGetProperty("id", out var idEl) ? idEl.GetString() : null;
                if (string.IsNullOrWhiteSpace(reference))
                    return null;

                Guid userId = Guid.Empty;
                if (resource.TryGetProperty("custom_id", out var customEl))
                {
                    Guid.TryParse(customEl.GetString(), out userId);
                }

                string? parentCaptureId = null;
                if (action == PayPalLedgerAction.Debit &&
                    resource.TryGetProperty("links", out var linksEl) &&
                    linksEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var link in linksEl.EnumerateArray())
                    {
                        if (link.TryGetProperty("rel", out var relEl) &&
                            string.Equals(relEl.GetString(), "up", StringComparison.OrdinalIgnoreCase) &&
                            link.TryGetProperty("href", out var hrefEl))
                        {
                            var href = hrefEl.GetString();
                            const string marker = "/captures/";
                            int idx = href?.IndexOf(marker, StringComparison.OrdinalIgnoreCase) ?? -1;
                            if (idx >= 0 && href is not null)
                            {
                                var candidate = href[(idx + marker.Length)..].Split('?', '/')[0].Trim();
                                if (!string.IsNullOrEmpty(candidate))
                                {
                                    parentCaptureId = candidate;
                                    break;
                                }
                            }
                        }
                    }
                }

                if (userId == Guid.Empty && (action != PayPalLedgerAction.Debit || string.IsNullOrWhiteSpace(parentCaptureId)))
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

                return new PayPalPaymentEvent
                {
                    Action = action,
                    Reference = reference,
                    CaptureId = parentCaptureId,
                    UserId = userId,
                    Amount = amount,
                    Currency = currency,
                    EntryType = entryType,
                    Description = description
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
            catch (Exception ex) when (ex is JsonException or ArgumentException)
            {
                _logger.LogWarning(ex, "PayPal webhook rejected: malformed event body.");
                return false;
            }
        }
    }
}
