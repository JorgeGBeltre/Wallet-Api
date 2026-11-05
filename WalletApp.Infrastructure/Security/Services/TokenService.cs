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

namespace WalletApp.Infrastructure.Security.Services
{
    public class TokenService : ITokenService
    {
        private readonly IConfiguration _configuration;
        private readonly IRsaKeyProvider _keyProvider;
        private RSA _rsaKey => _keyProvider.GetRsa();

        public TokenService(IConfiguration configuration, IRsaKeyProvider keyProvider)
        {
            _configuration = configuration;
            _keyProvider = keyProvider;
        }

        public string GenerateAccessToken(User user)
        {
            var claims = new List<Claim>
            {
                new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
                new Claim(JwtRegisteredClaimNames.Email, user.Email ?? string.Empty),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
                new Claim(JwtRegisteredClaimNames.Iat, DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64),
                new Claim("name", user.FullName ?? string.Empty),
                new Claim("kyc_status", user.KycStatus ?? "PENDING")
            };

            if (user.UserRoles != null)
            {
                foreach (var ur in user.UserRoles)
                {
                    if (ur.Role != null && !string.IsNullOrWhiteSpace(ur.Role.Name))
                    {
                        claims.Add(new Claim("role", ur.Role.Name));
                    }
                }
            }

            var signingKey = new RsaSecurityKey(_rsaKey) { KeyId = _keyProvider.KeyId };
            var credentials = new SigningCredentials(signingKey, SecurityAlgorithms.RsaSha256)
            {
                CryptoProviderFactory = new CryptoProviderFactory { CacheSignatureProviders = false }
            };

            var issuer = _configuration["JwtSettings:Issuer"] ?? _configuration["Jwt:Issuer"] ?? "WalletApp";
            var audience = _configuration["JwtSettings:Audience"] ?? _configuration["Jwt:Audience"] ?? "WalletAppClients";
            var expiresMinutes = double.TryParse(_configuration["JwtSettings:AccessTokenExpirationMinutes"] ?? _configuration["JwtSettings:ExpiryMinutes"] ?? _configuration["Jwt:ExpiryMinutes"], out var minutes) ? minutes : 15;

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
                ValidAudience = _configuration["JwtSettings:Audience"] ?? _configuration["Jwt:Audience"] ?? "WalletAppClients",
                ValidateIssuer = true,
                ValidIssuer = _configuration["JwtSettings:Issuer"] ?? _configuration["Jwt:Issuer"] ?? "WalletApp",
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new RsaSecurityKey(_rsaKey),
                ValidateLifetime = false // We want to validate expired tokens for refresh token flow
            };

            var tokenHandler = new JwtSecurityTokenHandler { MapInboundClaims = false };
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
