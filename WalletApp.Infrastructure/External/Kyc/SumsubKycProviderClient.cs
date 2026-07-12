using System;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Infrastructure.External.Kyc;

/// <summary>
/// Real Sumsub integration for minting a WebSDK/mobile SDK access token. Config-gated: when
/// "Kyc:Provider" is not "sumsub" or the API token/secret are empty, <see cref="IsConfigured"/>
/// is false and callers must not invoke <see cref="GetSdkTokenAsync"/> — they get the honest
/// Kyc.NotConfigured failure from <c>KycService</c> instead.
/// </summary>
public sealed class SumsubKycProviderClient : IKycProviderClient
{
    private const string SumsubProviderName = "sumsub";

    public static readonly Error NotConfiguredError =
        new("Kyc.NotConfigured", "Identity verification is not available yet.");

    private readonly HttpClient _httpClient;
    private readonly KycOptions _options;
    private readonly ILogger<SumsubKycProviderClient> _logger;

    public SumsubKycProviderClient(HttpClient httpClient, IOptions<KycOptions> options, ILogger<SumsubKycProviderClient> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _logger = logger;
    }

    public bool IsConfigured =>
        string.Equals(_options.Provider, SumsubProviderName, StringComparison.OrdinalIgnoreCase) &&
        !string.IsNullOrWhiteSpace(_options.ApiToken) &&
        !string.IsNullOrWhiteSpace(_options.SecretKey);

    public async Task<Result<KycTokenResponse>> GetSdkTokenAsync(Guid userId)
    {
        if (!IsConfigured)
        {
            // Defensive: KycService already checks IsConfigured, but never fabricate a token here either.
            return Result.Failure<KycTokenResponse>(NotConfiguredError);
        }

        // Config binding overwrites the class defaults with "" when a section key is present
        // but blank (e.g. a documented-but-unfilled appsettings entry) — fall back so a user
        // who only fills in Provider/ApiToken/SecretKey still gets working BaseUrl/LevelName.
        var baseUrl = string.IsNullOrWhiteSpace(_options.BaseUrl) ? "https://api.sumsub.com" : _options.BaseUrl;
        var levelName = string.IsNullOrWhiteSpace(_options.LevelName) ? "basic-kyc-level" : _options.LevelName;

        var pathWithQuery = $"/resources/accessTokens?userId={Uri.EscapeDataString(userId.ToString())}&levelName={Uri.EscapeDataString(levelName)}";
        const string method = "POST";
        const string body = ""; // empty body, per Sumsub's accessTokens endpoint

        var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var signature = BuildSignature(_options.SecretKey, ts, method, pathWithQuery, body);

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl.TrimEnd('/')}{pathWithQuery}");
        request.Headers.Add("X-App-Token", _options.ApiToken);
        request.Headers.Add("X-App-Access-Ts", ts.ToString());
        request.Headers.Add("X-App-Access-Sig", signature);
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");

        HttpResponseMessage response;
        try
        {
            response = await _httpClient.SendAsync(request);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Sumsub accessTokens request failed for user {UserId}.", userId);
            return Result.Failure<KycTokenResponse>(
                new Error("Kyc.ProviderUnavailable", "Identity verification provider is unavailable right now."));
        }

        var json = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning(
                "Sumsub accessTokens returned {Status} for user {UserId}.",
                (int)response.StatusCode, userId);
            return Result.Failure<KycTokenResponse>(
                new Error("Kyc.ProviderError", "Identity verification provider rejected the request."));
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            var token = doc.RootElement.TryGetProperty("token", out var tokenEl) ? tokenEl.GetString() : null;

            if (string.IsNullOrWhiteSpace(token))
            {
                _logger.LogWarning("Sumsub accessTokens response for user {UserId} did not contain a token.", userId);
                return Result.Failure<KycTokenResponse>(
                    new Error("Kyc.ProviderError", "Identity verification provider returned an unexpected response."));
            }

            return Result.Success(new KycTokenResponse
            {
                SdkToken = token,
                Provider = SumsubProviderName
            });
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Sumsub accessTokens response for user {UserId} could not be parsed.", userId);
            return Result.Failure<KycTokenResponse>(
                new Error("Kyc.ProviderError", "Identity verification provider returned an unexpected response."));
        }
    }

    /// <summary>
    /// Sumsub's documented request-signing scheme: HMAC-SHA256, keyed by the secret key, over
    /// the concatenation of (unix timestamp seconds) + (uppercase HTTP method) + (request path,
    /// including query string) + (raw request body bytes). Returned as a lowercase hex digest.
    /// Pure/deterministic so it is unit-testable without any HTTP call.
    /// </summary>
    public static string BuildSignature(string secretKey, long tsUnixSeconds, string method, string pathWithQuery, string body)
    {
        var headerBytes = Encoding.UTF8.GetBytes(tsUnixSeconds.ToString() + method.ToUpperInvariant() + pathWithQuery);
        var bodyBytes = Encoding.UTF8.GetBytes(body ?? string.Empty);

        var payload = new byte[headerBytes.Length + bodyBytes.Length];
        Buffer.BlockCopy(headerBytes, 0, payload, 0, headerBytes.Length);
        Buffer.BlockCopy(bodyBytes, 0, payload, headerBytes.Length, bodyBytes.Length);

        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secretKey));
        var hash = hmac.ComputeHash(payload);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
