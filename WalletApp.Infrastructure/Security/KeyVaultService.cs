using Azure.Identity;
using Azure.Security.KeyVault.Keys;
using Azure.Security.KeyVault.Keys.Cryptography;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using WalletApp.Domain.Interfaces;

namespace WalletApp.Infrastructure.Security
{
    public class KeyVaultService : IKeyVaultService
    {
        private const string DevFallbackSeed = "LocalDeveloperMasterKeySeed2025!!";
        private readonly IConfiguration _configuration;
        private readonly IEncryptionService _encryptionService;
        private readonly ILogger<KeyVaultService>? _logger;
        private readonly byte[] _localDevKey;

        public KeyVaultService(
            IConfiguration configuration,
            IEncryptionService encryptionService,
            ILogger<KeyVaultService>? logger = null,
            IHostEnvironment? environment = null)
        {
            _configuration = configuration;
            _encryptionService = encryptionService;
            _logger = logger;

            string? vaultUri = _configuration["AZURE_KEY_VAULT_URI"];
            string? configuredKek = _configuration["Security:LocalDevKek"];

            if (environment?.IsProduction() == true && string.IsNullOrWhiteSpace(vaultUri))
            {
                if (string.IsNullOrWhiteSpace(configuredKek) ||
                    configuredKek == DevFallbackSeed ||
                    Encoding.UTF8.GetByteCount(configuredKek) < 32)
                {
                    throw new InvalidOperationException(
                        "Production requires AZURE_KEY_VAULT_URI or a non-default Security:LocalDevKek of at least 32 UTF-8 bytes.");
                }
            }

            string localKek = string.IsNullOrWhiteSpace(configuredKek) ? DevFallbackSeed : configuredKek;
            using var sha256 = SHA256.Create();
            _localDevKey = sha256.ComputeHash(Encoding.UTF8.GetBytes(localKek));
        }

        public async Task<string> EncryptPrivateKeyAsync(byte[] privateKeyBytes)
        {
            string? vaultUri = _configuration["AZURE_KEY_VAULT_URI"];
            if (string.IsNullOrEmpty(vaultUri))
            {
                // Local development envelope encryption
                return _encryptionService.Encrypt(privateKeyBytes, _localDevKey);
            }

            try
            {
                // Production Azure Key Vault HSM encryption
                var keyClient = new KeyClient(new Uri(vaultUri), new DefaultAzureCredential());
                var key = await keyClient.GetKeyAsync("walletapp-kek");
                var cryptoClient = new CryptographyClient(key.Value.Id, new DefaultAzureCredential());

                var encryptResult = await cryptoClient.EncryptAsync(EncryptionAlgorithm.RsaOaep256, privateKeyBytes);
                return Convert.ToBase64String(encryptResult.Ciphertext);
            }
            catch (Exception ex)
            {
                // Fail closed in production when Key Vault is configured
                _logger?.LogError(ex, "Azure Key Vault encryption failed: {ErrorMessage}", ex.Message);
                throw;
            }
        }

        public async Task<byte[]> DecryptPrivateKeyAsync(string encryptedPrivateKey)
        {
            string? vaultUri = _configuration["AZURE_KEY_VAULT_URI"];
            if (string.IsNullOrEmpty(vaultUri))
            {
                // Local development envelope decryption
                return _encryptionService.Decrypt(encryptedPrivateKey, _localDevKey);
            }

            try
            {
                // Production Azure Key Vault HSM decryption
                var keyClient = new KeyClient(new Uri(vaultUri), new DefaultAzureCredential());
                var key = await keyClient.GetKeyAsync("walletapp-kek");
                var cryptoClient = new CryptographyClient(key.Value.Id, new DefaultAzureCredential());

                var cipherBytes = Convert.FromBase64String(encryptedPrivateKey);
                var decryptResult = await cryptoClient.DecryptAsync(EncryptionAlgorithm.RsaOaep256, cipherBytes);
                return decryptResult.Plaintext;
            }
            catch (Exception ex)
            {
                // Fail closed in production when Key Vault is configured
                _logger?.LogError(ex, "Azure Key Vault decryption failed: {ErrorMessage}", ex.Message);
                throw;
            }
        }
    }
}
