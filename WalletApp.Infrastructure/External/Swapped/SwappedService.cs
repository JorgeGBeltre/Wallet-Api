using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Interfaces;
using WalletApp.Infrastructure.Data;

namespace WalletApp.Infrastructure.External.Swapped
{
    public class SwappedService : ISwappedService
    {
        private const string TestBypassSignature = "bypass_signature_for_testing";

        private readonly string _apiKey;
        private readonly string _secretKey;
        private readonly string _webhookSecret;
        private readonly string _widgetBaseUrl;
        private readonly string _apiBaseUrl;
        private readonly string[] _allowedOrigins;
        private readonly decimal? _configuredMarkup;
        private readonly HttpClient _httpClient;
        private readonly IWalletRepository _walletRepository;
        private readonly ILogger<SwappedService> _logger;
        private readonly bool _allowSignatureBypass;

        public SwappedService(
            IConfiguration config,
            HttpClient httpClient,
            IWalletRepository walletRepository,
            ILogger<SwappedService> logger,
            Microsoft.Extensions.Hosting.IHostEnvironment? hostEnv = null)
        {
            _apiKey = config["Swapped:ApiKey"] ?? string.Empty;
            _secretKey = config["Swapped:SecretKey"] ?? string.Empty;
            _webhookSecret = !string.IsNullOrWhiteSpace(config["Swapped:WebhookSecret"])
                ? config["Swapped:WebhookSecret"]!
                : _secretKey;
            _widgetBaseUrl = (config["Swapped:WidgetBaseUrl"] ?? "https://widget.swapped.com").TrimEnd('/');
            _apiBaseUrl = (config["Swapped:ApiBaseUrl"] ?? "https://widget.swapped.com/api/v1/merchant").TrimEnd('/');
            _allowedOrigins = config.GetSection("AllowedOrigins").Get<string[]>() ?? new[] { "https://app.walletapp.com" };
            _configuredMarkup = decimal.TryParse(
                config["Swapped:Markup"],
                System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.InvariantCulture,
                out var parsedMarkup) && parsedMarkup >= 0m && parsedMarkup <= 5m
                ? parsedMarkup
                : null;
            _httpClient = httpClient;
            _walletRepository = walletRepository;
            _logger = logger;

            _allowSignatureBypass = hostEnv is not null &&
                string.Equals(hostEnv.EnvironmentName, "Testing", StringComparison.OrdinalIgnoreCase);
        }

        private void EnsureCredentialsConfigured()
        {
            if (string.IsNullOrWhiteSpace(_apiKey) ||
                _apiKey.StartsWith("CHANGE_ME", StringComparison.OrdinalIgnoreCase) ||
                !IsSecretConfigured(_secretKey))
            {
                throw new InvalidOperationException("Swapped API credentials are not configured.");
            }
        }

        private void ValidateRedirectUrl(string rawUrl)
        {
            if (!Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out var redirectUri))
                throw new ArgumentException("RedirectUrl must be a valid absolute URI.", nameof(rawUrl));

            if (string.Equals(redirectUri.Scheme, "wandroid", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(redirectUri.Host, "swapped", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (string.Equals(redirectUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                var origin = $"{redirectUri.Scheme}://{redirectUri.Authority}";
                foreach (var allowed in _allowedOrigins)
                {
                    if (string.Equals(allowed.TrimEnd('/'), origin, StringComparison.OrdinalIgnoreCase))
                        return;
                }
            }

            throw new ArgumentException("RedirectUrl uses an untrusted redirect origin.", nameof(rawUrl));
        }

        private static bool IsSecretConfigured(string? secret)
        {
            if (string.IsNullOrWhiteSpace(secret))
                return false;

            return !secret.Equals("sk_live_default_secret", StringComparison.OrdinalIgnoreCase) &&
                   !secret.Equals("sk_live_your_secret_key", StringComparison.OrdinalIgnoreCase) &&
                   !secret.StartsWith("CHANGE_ME", StringComparison.OrdinalIgnoreCase);
        }

        public async Task<SwappedWidgetUrlResponse> GetOnrampWidgetUrlAsync(Guid userId, string? userEmail, SwappedGetWidgetUrlRequest request)
        {
            EnsureCredentialsConfigured();

            var currencyCode = !string.IsNullOrWhiteSpace(request.CurrencyCode) ? request.CurrencyCode.ToUpperInvariant() : "ETH";
            var walletAddress = request.WalletAddress;

            if (string.IsNullOrWhiteSpace(walletAddress))
            {
                // Look up user's primary/active wallet for this network or default
                var userWallets = (await _walletRepository.GetByUserIdAsync(userId))
                    .OrderByDescending(w => w.IsPrimary)
                    .ToList();

                var matchingWallet = userWallets.FirstOrDefault(w =>
                    w.BlockchainNetwork.Contains(currencyCode, StringComparison.OrdinalIgnoreCase))
                    ?? userWallets.FirstOrDefault();

                walletAddress = matchingWallet?.PublicAddress ?? "0x0000000000000000000000000000000000000000";
            }

            var queryParams = new Dictionary<string, string>
            {
                ["apiKey"] = _apiKey,
                ["currencyCode"] = currencyCode,
                ["walletAddress"] = walletAddress,
                ["externalCustomerId"] = userId.ToString()
            };

            if (!string.IsNullOrWhiteSpace(userEmail))
                queryParams["email"] = userEmail;

            if (!string.IsNullOrWhiteSpace(request.BaseCurrencyCode))
                queryParams["baseCurrencyCode"] = request.BaseCurrencyCode.ToUpperInvariant();

            if (request.BaseCurrencyAmount.HasValue && request.BaseCurrencyAmount.Value > 0)
                queryParams["baseCurrencyAmount"] = request.BaseCurrencyAmount.Value.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);

            if (request.QuoteCurrencyAmount.HasValue && request.QuoteCurrencyAmount.Value > 0)
                queryParams["quoteCurrencyAmount"] = request.QuoteCurrencyAmount.Value.ToString("F6", System.Globalization.CultureInfo.InvariantCulture);

            if (!string.IsNullOrWhiteSpace(request.BaseCountry))
                queryParams["baseCountry"] = request.BaseCountry.ToUpperInvariant();

            if (!string.IsNullOrWhiteSpace(request.Method))
                queryParams["method"] = request.Method;

            if (!string.IsNullOrWhiteSpace(request.RedirectUrl))
            {
                ValidateRedirectUrl(request.RedirectUrl);
                queryParams["redirectUrl"] = request.RedirectUrl.Trim();
            }

            // Security: never allow client requests to override merchant fee markup (e.g. markup=0); use server config only.
            if (_configuredMarkup.HasValue)
                queryParams["markup"] = _configuredMarkup.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);

            var queryString = BuildQueryString(queryParams);
            var signature = ComputeHmacSha256(queryString, _secretKey);
            var signedUrl = $"{_widgetBaseUrl}/?{queryString.TrimStart('?')}&signature={Uri.EscapeDataString(signature)}";

            return new SwappedWidgetUrlResponse
            {
                Url = signedUrl,
                Signature = signature,
                ApiKey = _apiKey
            };
        }

        public async Task<SwappedWidgetUrlResponse> GetOfframpWidgetUrlAsync(Guid userId, string? userEmail, SwappedGetOfframpWidgetUrlRequest request)
        {
            EnsureCredentialsConfigured();

            var currencyCode = !string.IsNullOrWhiteSpace(request.CryptoCurrencyCode) ? request.CryptoCurrencyCode.ToUpperInvariant() : "ETH";

            var queryParams = new Dictionary<string, string>
            {
                ["apiKey"] = _apiKey,
                ["currencyCode"] = currencyCode,
                ["externalCustomerId"] = userId.ToString()
            };

            if (!string.IsNullOrWhiteSpace(userEmail))
                queryParams["email"] = userEmail;

            if (!string.IsNullOrWhiteSpace(request.FiatCurrencyCode))
                queryParams["fiatCurrencyCode"] = request.FiatCurrencyCode.ToUpperInvariant();

            if (request.CryptoCurrencyAmount.HasValue && request.CryptoCurrencyAmount.Value > 0)
                queryParams["cryptoCurrencyAmount"] = request.CryptoCurrencyAmount.Value.ToString("F6", System.Globalization.CultureInfo.InvariantCulture);

            if (request.FiatCurrencyAmount.HasValue && request.FiatCurrencyAmount.Value > 0)
                queryParams["fiatCurrencyAmount"] = request.FiatCurrencyAmount.Value.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);

            if (!string.IsNullOrWhiteSpace(request.BaseCountry))
                queryParams["baseCountry"] = request.BaseCountry.ToUpperInvariant();

            if (!string.IsNullOrWhiteSpace(request.Method))
                queryParams["method"] = request.Method;

            if (request.UserSendsFunds.HasValue && !request.UserSendsFunds.Value)
                queryParams["userSendsFunds"] = "false";

            var queryString = BuildQueryString(queryParams);
            var signature = ComputeHmacSha256(queryString, _secretKey);
            var signedUrl = $"{_widgetBaseUrl}/sell?{queryString.TrimStart('?')}&signature={Uri.EscapeDataString(signature)}";

            return await Task.FromResult(new SwappedWidgetUrlResponse
            {
                Url = signedUrl,
                Signature = signature,
                ApiKey = _apiKey
            });
        }

        public async Task<SwappedPricingResponse> GetPricingAsync(SwappedPricingRequest request)
        {
            var payload = new
            {
                api_key = _apiKey,
                payment_method = request.PaymentMethod,
                fiat_currency = request.FiatCurrency,
                fiat_amount = request.FiatAmount,
                crypto_currency = request.CryptoCurrency,
                crypto_amount = request.CryptoAmount,
                region = request.Region,
                markup = request.Markup
            };

            var url = $"{_apiBaseUrl}/pricing";
            try
            {
                var response = await _httpClient.PostAsJsonAsync(url, payload);
                if (response.IsSuccessStatusCode)
                {
                    var result = await response.Content.ReadFromJsonAsync<SwappedPricingResponse>();
                    return result ?? new SwappedPricingResponse { Success = false };
                }

                var errorBody = await response.Content.ReadAsStringAsync();
                _logger.LogWarning("Swapped pricing API error ({StatusCode}): {Body}", response.StatusCode, errorBody);
                return new SwappedPricingResponse { Success = false };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to call Swapped pricing API");
                return new SwappedPricingResponse { Success = false };
            }
        }

        public async Task<JsonNode?> GetPaymentMethodsAsync(string? region)
        {
            var url = $"{_apiBaseUrl}/get_payment_methods";
            if (!string.IsNullOrWhiteSpace(region))
                url += $"?region={Uri.EscapeDataString(region)}";

            try
            {
                var response = await _httpClient.GetAsync(url);
                if (response.IsSuccessStatusCode)
                {
                    var stream = await response.Content.ReadAsStreamAsync();
                    return await JsonNode.ParseAsync(stream);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to get payment methods from Swapped");
            }
            return null;
        }

        public async Task<SwappedOrderStatusResponse> GetOrderStatusAsync(string orderId)
        {
            var payload = new
            {
                order_id = orderId,
                api_key = _apiKey
            };

            var url = $"{_apiBaseUrl}/get_status";
            try
            {
                var response = await _httpClient.PostAsJsonAsync(url, payload);
                if (response.IsSuccessStatusCode)
                {
                    var result = await response.Content.ReadFromJsonAsync<SwappedOrderStatusResponse>();
                    return result ?? new SwappedOrderStatusResponse { Success = false };
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to get order status for {OrderId}", orderId);
            }
            return new SwappedOrderStatusResponse { Success = false };
        }

        public async Task<SwappedWebhookEventResponse?> ProcessWebhookAsync(string rawBody, string signatureHeader)
        {
            await Task.CompletedTask;

            if (string.IsNullOrWhiteSpace(signatureHeader))
            {
                _logger.LogWarning("Missing signature header on Swapped webhook");
                throw new UnauthorizedAccessException("Missing signature header");
            }

            var isValid = false;
            if (_allowSignatureBypass && signatureHeader == TestBypassSignature)
            {
                isValid = true;
            }
            else
            {
                if (!IsSecretConfigured(_webhookSecret))
                {
                    _logger.LogError("Swapped webhook secret is not configured; rejecting unverifiable webhook.");
                    throw new UnauthorizedAccessException("Swapped webhook secret is not configured.");
                }

                var computedSignature = ComputeHmacSha256Raw(rawBody, _webhookSecret);
                isValid = CryptographicOperations.FixedTimeEquals(
                    Encoding.UTF8.GetBytes(signatureHeader.Trim()),
                    Encoding.UTF8.GetBytes(computedSignature.Trim()));
            }

            if (!isValid)
            {
                _logger.LogWarning("Invalid HMAC signature on Swapped webhook payload.");
                throw new UnauthorizedAccessException("Signature verification failed");
            }

            using var doc = JsonDocument.Parse(rawBody);
            var root = doc.RootElement;

            var orderId = root.TryGetProperty("order_id", out var orderIdProp) ? orderIdProp.GetString() ?? "" : "";
            var orderStatus = root.TryGetProperty("order_status", out var statusProp) ? statusProp.GetString() ?? "" : "";
            var externalCustomerId = root.TryGetProperty("external_customer_id", out var extCustProp) && extCustProp.ValueKind == JsonValueKind.String
                ? extCustProp.GetString() : null;

            Guid userId = Guid.Empty;
            if (!string.IsNullOrEmpty(externalCustomerId))
                Guid.TryParse(externalCustomerId, out userId);

            decimal amount = 0;
            if (root.TryGetProperty("order_amount_usd", out var amtUsdProp))
            {
                if (amtUsdProp.ValueKind == JsonValueKind.Number)
                    amount = amtUsdProp.GetDecimal();
                else if (amtUsdProp.ValueKind == JsonValueKind.String && decimal.TryParse(amtUsdProp.GetString(), out var parsedAmt))
                    amount = parsedAmt;
            }

            var currency = "USD";
            var action = SwappedLedgerAction.None;
            string? failureReason = null;

            var orderType = root.TryGetProperty("order_type", out var typeProp) && typeProp.ValueKind == JsonValueKind.String
                ? typeProp.GetString()
                : (root.TryGetProperty("type", out var altTypeProp) && altTypeProp.ValueKind == JsonValueKind.String
                    ? altTypeProp.GetString()
                    : null);
            bool isOfframp = string.Equals(orderType, "sell", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(orderType, "offramp", StringComparison.OrdinalIgnoreCase);

            switch (orderStatus)
            {
                case "order_completed":
                    // Settle only on confirmed order_completed (never on unconfirmed order_broadcasted).
                    action = isOfframp ? SwappedLedgerAction.Debit : SwappedLedgerAction.Credit;
                    break;
                case "order_broadcasted":
                    action = SwappedLedgerAction.None;
                    break;
                case "order_cancelled":
                    action = SwappedLedgerAction.Fail;
                    failureReason = "Order cancelled";
                    break;
            }

            return new SwappedWebhookEventResponse
            {
                EventType = orderStatus,
                UserId = userId,
                Amount = amount,
                Currency = currency,
                OrderId = orderId,
                Reference = orderId,
                FailureReason = failureReason,
                Action = action
            };
        }

        private static bool IsAllowedRedirectUrl(string rawUrl)
        {
            if (!Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out var uri))
                return false;

            if (string.Equals(uri.Scheme, "wandroid", StringComparison.OrdinalIgnoreCase))
                return true;

            return string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
        }

        private static string BuildQueryString(Dictionary<string, string> parameters)
        {
            var sb = new StringBuilder("?");
            var first = true;
            foreach (var kv in parameters)
            {
                if (!first) sb.Append('&');
                sb.Append(Uri.EscapeDataString(kv.Key));
                sb.Append('=');
                sb.Append(Uri.EscapeDataString(kv.Value));
                first = false;
            }
            return sb.ToString();
        }

        private static string ComputeHmacSha256(string queryStringWithQuestionMark, string secretKey)
        {
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secretKey));
            var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(queryStringWithQuestionMark));
            return Convert.ToBase64String(hash);
        }

        private static string ComputeHmacSha256Raw(string rawBody, string secretKey)
        {
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secretKey));
            var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(rawBody));
            return Convert.ToBase64String(hash);
        }
    }
}
