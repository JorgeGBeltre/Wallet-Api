using System;
using System.Security.Cryptography;
using WalletApp.Domain.Interfaces;

namespace WalletApp.Infrastructure.Security.Services
{
    public class EncryptionService : IEncryptionService
    {
        public string Encrypt(byte[] plainBytes, byte[] key)
        {
            if (key.Length != 32)
                throw new ArgumentException("Key must be 256 bits (32 bytes).");

            var nonce = new byte[AesGcm.NonceByteSizes.MaxSize]; // 12 bytes
            var tag = new byte[AesGcm.TagByteSizes.MaxSize]; // 16 bytes
            var cipherText = new byte[plainBytes.Length];

            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(nonce);
            }

            using (var aesGcm = new AesGcm(key, tagSizeInBytes: 16))
            {
                aesGcm.Encrypt(nonce, plainBytes, cipherText, tag);
            }

            // payload structure: nonce (12) + tag (16) + cipherText (variable)
            var result = new byte[nonce.Length + tag.Length + cipherText.Length];
            Buffer.BlockCopy(nonce, 0, result, 0, nonce.Length);
            Buffer.BlockCopy(tag, 0, result, nonce.Length, tag.Length);
            Buffer.BlockCopy(cipherText, 0, result, nonce.Length + tag.Length, cipherText.Length);

            return Convert.ToBase64String(result);
        }

        public byte[] Decrypt(string cipherText, byte[] key)
        {
            if (key.Length != 32)
                throw new ArgumentException("Key must be 256 bits (32 bytes).");

            var rawBytes = Convert.FromBase64String(cipherText);

            int nonceSize = AesGcm.NonceByteSizes.MaxSize; // 12
            int tagSize = AesGcm.TagByteSizes.MaxSize; // 16

            if (rawBytes.Length < nonceSize + tagSize)
                throw new ArgumentException("Invalid cipherText length.");

            var nonce = new byte[nonceSize];
            var tag = new byte[tagSize];
            var cipherBytes = new byte[rawBytes.Length - nonceSize - tagSize];

            Buffer.BlockCopy(rawBytes, 0, nonce, 0, nonceSize);
            Buffer.BlockCopy(rawBytes, nonceSize, tag, 0, tagSize);
            Buffer.BlockCopy(rawBytes, nonceSize + tagSize, cipherBytes, 0, cipherBytes.Length);

            var plainBytes = new byte[cipherBytes.Length];

            using (var aesGcm = new AesGcm(key, tagSizeInBytes: 16))
            {
                aesGcm.Decrypt(nonce, cipherBytes, tag, plainBytes);
            }

            return plainBytes;
        }
    }
}
