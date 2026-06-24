using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;

namespace WalletApp.Security.Services
{
    public class TokenService : ITokenService
    {
        private readonly IConfiguration _configuration;
        private static readonly RSA _rsaKey = RSA.Create(2048); // Static fallback for dev so it survives restarts

        public TokenService(IConfiguration configuration)
        {
            _configuration = configuration;
            
            // Try to load configured RSA Private Key if available
            var privateKeyPem = _configuration["Jwt:RsaPrivateKey"];
            if (!string.IsNullOrEmpty(privateKeyPem))
            {
                try
                {
                    _rsaKey.ImportFromPem(privateKeyPem);
                }
                catch
                {
                    // Fallback to auto-generated RSA key if import fails
                }
            }
        }

        public string GenerateAccessToken(User user)
        {
            var claims = new List<Claim>
            {
                new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
                new Claim(JwtRegisteredClaimNames.Email, user.Email),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
                new Claim(ClaimTypes.Name, user.FullName),
                new Claim("kyc_status", user.KycStatus)
            };

            var credentials = new SigningCredentials(new RsaSecurityKey(_rsaKey), SecurityAlgorithms.RsaSha256)
            {
                CryptoProviderFactory = new CryptoProviderFactory { CacheSignatureProviders = false }
            };

            var issuer = _configuration["Jwt:Issuer"] ?? "WalletApp";
            var audience = _configuration["Jwt:Audience"] ?? "WalletAppClient";
            var expiresMinutes = double.TryParse(_configuration["Jwt:ExpiryMinutes"], out var minutes) ? minutes : 15;

            var token = new JwtSecurityToken(
                issuer: issuer,
                audience: audience,
                claims: claims,
                expires: DateTime.UtcNow.AddMinutes(expiresMinutes),
                signingCredentials: credentials);

            return new JwtSecurityTokenHandler().WriteToken(token);
        }

        public string GenerateRefreshToken()
        {
            var randomNumber = new byte[64];
            using var rng = RandomNumberGenerator.Create();
            rng.GetBytes(randomNumber);
            return Convert.ToBase64String(randomNumber);
        }

        public ClaimsPrincipal? GetPrincipalFromExpiredToken(string token)
        {
            var tokenValidationParameters = new TokenValidationParameters
            {
                ValidateAudience = true,
                ValidAudience = _configuration["Jwt:Audience"] ?? "WalletAppClient",
                ValidateIssuer = true,
                ValidIssuer = _configuration["Jwt:Issuer"] ?? "WalletApp",
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new RsaSecurityKey(_rsaKey),
                ValidateLifetime = false // We want to validate expired tokens for refresh token flow
            };

            var tokenHandler = new JwtSecurityTokenHandler();
            var principal = tokenHandler.ValidateToken(token, tokenValidationParameters, out var securityToken);
            
            if (securityToken is not JwtSecurityToken jwtSecurityToken || 
                !jwtSecurityToken.Header.Alg.Equals(SecurityAlgorithms.RsaSha256, StringComparison.InvariantCultureIgnoreCase))
            {
                throw new SecurityTokenException("Invalid token");
            }

            return principal;
        }
    }
}
