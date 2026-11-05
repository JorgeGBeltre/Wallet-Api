using Google.Apis.Auth;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using WalletApp.Application.Interfaces;

namespace WalletApp.Infrastructure.Security.Services
{
    /// <summary>
    /// Validates Google OAuth ID tokens using <see cref="GoogleJsonWebSignature"/>, enforcing
    /// audience validation against the configured web client id (Authentication:Google:ClientId)
    /// and requiring EmailVerified == true.
    /// </summary>
    public class GoogleTokenValidator : IGoogleTokenValidator
    {
        private readonly IConfiguration _configuration;
        private readonly ILogger<GoogleTokenValidator> _logger;

        public GoogleTokenValidator(IConfiguration configuration, ILogger<GoogleTokenValidator> logger)
        {
            _configuration = configuration;
            _logger = logger;
        }

        public async Task<GoogleTokenPayload?> ValidateAsync(string idToken, CancellationToken ct = default)
        {
            var clientId = _configuration["Authentication:Google:ClientId"];
            if (string.IsNullOrWhiteSpace(clientId))
            {
                // Audience validation is a required security control — never skip it.
                _logger.LogError("Authentication:Google:ClientId is not configured; refusing to validate Google tokens without an audience check.");
                return null;
            }

            try
            {
                var settings = new GoogleJsonWebSignature.ValidationSettings
                {
                    Audience = new[] { clientId }
                };

                var payload = await GoogleJsonWebSignature.ValidateAsync(idToken, settings);
                if (!payload.EmailVerified)
                {
                    _logger.LogWarning("Rejected Google ID token because EmailVerified is false for subject {Subject}.", payload.Subject);
                    return null;
                }

                return new GoogleTokenPayload(payload.Subject, payload.Email, payload.Name);
            }
            catch (InvalidJwtException ex)
            {
                _logger.LogWarning(ex, "Google ID token validation failed.");
                return null;
            }
        }
    }
}
