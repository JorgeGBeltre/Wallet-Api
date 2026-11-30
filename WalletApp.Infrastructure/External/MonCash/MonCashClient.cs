using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;

using WalletApp.Application.Interfaces;

namespace WalletApp.Infrastructure.External.MonCash
{
    public class MonCashClient : IMonCashClient
    {
        private readonly HttpClient _httpClient;
        private readonly IConfiguration _configuration;
        private string? _cachedToken;
        private DateTime _tokenExpiry = DateTime.MinValue;

        public MonCashClient(HttpClient httpClient, IConfiguration configuration)
        {
            _httpClient = httpClient;
            _configuration = configuration;
        }

        private string ClientId => _configuration["MonCash:ClientId"] ?? "sandbox_client_id_placeholder";
        private string ClientSecret => _configuration["MonCash:ClientSecret"] ?? "sandbox_secret_placeholder";
        private bool IsLive =>
            string.Equals(_configuration["MonCash:Mode"], "live", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(_configuration["MonCash:IsSandbox"], "false", StringComparison.OrdinalIgnoreCase);

        private string BaseUrl => IsLive
            ? "https://moncashbutton.digicelgroup.com/Api"
            : "https://sandbox.moncashbutton.digicelgroup.com/Api";

        private string RedirectBaseUrl => IsLive
            ? "https://moncashbutton.digicelgroup.com/Moncash-middleware"
            : "https://sandbox.moncashbutton.digicelgroup.com/Moncash-middleware";

        private async Task<string> GetAccessTokenAsync()
        {
            if (!string.IsNullOrEmpty(_cachedToken) && _tokenExpiry > DateTime.UtcNow)
            {
                return _cachedToken;
            }

            string tokenUrl = $"{BaseUrl}/oauth/token";
            var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{ClientId}:{ClientSecret}"));

            var request = new HttpRequestMessage(HttpMethod.Post, tokenUrl);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);

            var keyValues = new List<KeyValuePair<string, string>>
            {
                new("scope", "read,write"),
                new("grant_type", "client_credentials")
            };
            request.Content = new FormUrlEncodedContent(keyValues);

            var response = await _httpClient.SendAsync(request);
            if (!response.IsSuccessStatusCode)
            {
                var err = await response.Content.ReadAsStringAsync();
                throw new InvalidOperationException($"MonCash token request failed ({(int)response.StatusCode}): {err}");
            }

            var responseContent = await response.Content.ReadAsStringAsync();
            var tokenResponse = JsonSerializer.Deserialize<MonCashOauthResponse>(responseContent);
            
            if (tokenResponse != null)
            {
                _cachedToken = tokenResponse.AccessToken;
                _tokenExpiry = DateTime.UtcNow.AddSeconds(tokenResponse.ExpiresIn - 60);
                return _cachedToken;
            }

            throw new InvalidOperationException("Failed to parse MonCash token response.");
        }

        public async Task<MonCashPaymentResult> CreatePaymentAsync(string orderId, decimal amount)
        {
            try
            {
                string token = await GetAccessTokenAsync();
                string url = $"{BaseUrl}/v1/CreatePayment";

                var request = new HttpRequestMessage(HttpMethod.Post, url);
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

                var body = new
                {
                    amount = (int)amount, // MonCash amount is in HTG (integer)
                    orderId = orderId
                };

                request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");

                var response = await _httpClient.SendAsync(request);
                if (!response.IsSuccessStatusCode)
                {
                    var err = await response.Content.ReadAsStringAsync();
                    return new MonCashPaymentResult(false, null, null, $"MonCash CreatePayment failed ({(int)response.StatusCode}): {err}");
                }

                var content = await response.Content.ReadAsStringAsync();
                var creationResult = JsonSerializer.Deserialize<MonCashCreationResponse>(content);

                if (creationResult != null && creationResult.PaymentToken != null)
                {
                    string redirectUrl = $"{RedirectBaseUrl}/Payment/Redirect?token={creationResult.PaymentToken.Token}";
                    return new MonCashPaymentResult(true, creationResult.PaymentToken.Token, redirectUrl, null);
                }

                return new MonCashPaymentResult(false, null, null, "Failed to create payment in MonCash.");
            }
            catch (Exception ex)
            {
                return new MonCashPaymentResult(false, null, null, $"MonCash CreatePayment error: {ex.Message}");
            }
        }

        public async Task<MonCashCaptureResult> RetrieveTransactionAsync(string transactionId)
        {
            try
            {
                string token = await GetAccessTokenAsync();
                string url = $"{BaseUrl}/v1/RetrieveTransactionPayment";

                var request = new HttpRequestMessage(HttpMethod.Post, url);
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

                var body = new { transactionId = transactionId };
                request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");

                var response = await _httpClient.SendAsync(request);
                if (!response.IsSuccessStatusCode)
                {
                    return new MonCashCaptureResult("FAILED", 0m, "");
                }

                var content = await response.Content.ReadAsStringAsync();
                var capture = JsonSerializer.Deserialize<MonCashCaptureResponse>(content);
                return new MonCashCaptureResult(capture?.Payment?.Status ?? "FAILED", capture?.Payment?.Amount ?? 0, capture?.Payment?.TransactionId ?? "");
            }
            catch
            {
                return new MonCashCaptureResult("FAILED", 0m, "");
            }
        }
    }



    internal class MonCashOauthResponse
    {
        [JsonPropertyName("access_token")]
        public string AccessToken { get; set; } = string.Empty;
        
        [JsonPropertyName("expires_in")]
        public int ExpiresIn { get; set; }
    }

    internal class MonCashCreationResponse
    {
        [JsonPropertyName("payment_token")]
        public MonCashTokenDetails? PaymentToken { get; set; }
    }

    internal class MonCashTokenDetails
    {
        [JsonPropertyName("token")]
        public string Token { get; set; } = string.Empty;
    }

    internal class MonCashCaptureResponse
    {
        [JsonPropertyName("payment")]
        public MonCashPaymentDetails? Payment { get; set; }
    }

    internal class MonCashPaymentDetails
    {
        [JsonPropertyName("status")]
        public string Status { get; set; } = string.Empty;

        [JsonPropertyName("amount")]
        public decimal Amount { get; set; }

        [JsonPropertyName("transaction_id")]
        public string TransactionId { get; set; } = string.Empty;
    }
}
