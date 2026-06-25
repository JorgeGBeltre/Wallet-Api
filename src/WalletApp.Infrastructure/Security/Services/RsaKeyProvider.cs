using System;
using System.IO;
using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using WalletApp.Domain.Interfaces;

namespace WalletApp.Infrastructure.Security.Services
{
    /// <summary>
    /// Loads the RS256 signing key from configuration (Key Vault / env) when available,
    /// otherwise generates a development key that is persisted to disk so it survives
    /// application restarts (and is therefore consistent across signer and validator).
    /// </summary>
    public sealed class RsaKeyProvider : IRsaKeyProvider
    {
        private readonly RSA _rsa;

        public string KeyId { get; }

        public RsaKeyProvider(IConfiguration configuration)
        {
            _rsa = RSA.Create(2048);

            // 1. Preferred: PEM-encoded private key injected via config / Key Vault.
            var privateKeyPem = configuration["Jwt:RsaPrivateKey"];
            if (!string.IsNullOrWhiteSpace(privateKeyPem))
            {
                _rsa.ImportFromPem(privateKeyPem);
                KeyId = ComputeKeyId(_rsa);
                return;
            }

            // 2. Development fallback: persist a generated key under the data dir so the
            //    same key is reused on every restart (HMAC-style "secret survives restarts").
            var keyPath = configuration["Jwt:RsaKeyFile"]
                ?? Path.Combine(AppContext.BaseDirectory, "jwt-signing-key.pem");

            if (File.Exists(keyPath))
            {
                _rsa.ImportFromPem(File.ReadAllText(keyPath));
            }
            else
            {
                File.WriteAllText(keyPath, _rsa.ExportPkcs8PrivateKeyPem());
            }

            KeyId = ComputeKeyId(_rsa);
        }

        public RSA GetRsa() => _rsa;

        private static string ComputeKeyId(RSA rsa)
        {
            var publicKey = rsa.ExportSubjectPublicKeyInfo();
            var hash = SHA256.HashData(publicKey);
            return Convert.ToHexString(hash, 0, 8).ToLowerInvariant();
        }
    }
}
