using System;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using WalletApp.Application.Interfaces;

namespace WalletApp.Infrastructure.Security.Services;

/// <summary>
/// Validates Firebase Auth ID tokens minted for Phone Sign-In against Google's securetoken JWKS
/// and enforces issuer/audience matching Authentication:Firebase:ProjectId.
/// </summary>
public sealed class FirebasePhoneTokenValidator : IFirebasePhoneTokenValidator
{
    private const string JwksUrl = "https://www.googleapis.com/service_accounts/v1/jwk/securetoken@system.gserviceaccount.com";
    private const string CacheKey = "firebase_securetoken_jwks";

    private readonly HttpClient _httpClient;
    private readonly IConfiguration _configuration;
    private readonly IMemoryCache _cache;
    private readonly ILogger<FirebasePhoneTokenValidator> _logger;

    public FirebasePhoneTokenValidator(
        HttpClient httpClient,
        IConfiguration configuration,
        IMemoryCache cache,
        ILogger<FirebasePhoneTokenValidator> logger)
    {
        _httpClient = httpClient;
        _configuration = configuration;
        _cache = cache;
        _logger = logger;
    }

    public async Task<string?> ValidatePhoneAsync(string firebaseIdToken, CancellationToken ct = default)
    {
        var projectId = _configuration["Authentication:Firebase:ProjectId"];
        if (string.IsNullOrWhiteSpace(projectId) ||
            projectId.StartsWith("CHANGE_ME", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(firebaseIdToken) || firebaseIdToken.Count(c => c == '.') != 2)
            return null;

        try
        {
            var jwks = await _cache.GetOrCreateAsync(CacheKey, async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(6);
                var json = await _httpClient.GetStringAsync(JwksUrl, ct);
                return new JsonWebKeySet(json);
            });

            if (jwks is null)
                return null;

            var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
            var validationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = $"https://securetoken.google.com/{projectId}",
                ValidateAudience = true,
                ValidAudience = projectId,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                IssuerSigningKeys = jwks.GetSigningKeys()
            };

            var principal = handler.ValidateToken(firebaseIdToken, validationParameters, out _);
            var phone = principal.FindFirst("phone_number")?.Value;
            return string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Firebase Phone ID token validation failed.");
            return null;
        }
    }
}

