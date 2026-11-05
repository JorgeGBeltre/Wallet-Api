using Konscious.Security.Cryptography;
using System;
using System.Security.Cryptography;
using System.Text;
using WalletApp.Domain.Interfaces;

namespace WalletApp.Infrastructure.Security.Services
{
    public class Argon2Service : IArgon2Service
    {
        private const int Iterations = 4;
        private const int MemorySize = 65536; // 64MB in KB (65536 KB)
        private const int DegreeOfParallelism = 2;
        private const int HashLength = 32;

        public string HashPassword(string password, byte[] salt)
        {
            using var argon2 = new Argon2id(Encoding.UTF8.GetBytes(password))
            {
                Salt = salt,
                Iterations = Iterations,
                MemorySize = MemorySize,
                DegreeOfParallelism = DegreeOfParallelism
            };

            byte[] hash = argon2.GetBytes(HashLength);
            return Convert.ToBase64String(hash);
        }

        public bool VerifyPassword(string password, string hash, byte[] salt)
        {
            if (string.IsNullOrEmpty(password) || string.IsNullOrWhiteSpace(hash) || salt is null || salt.Length == 0)
                return false;

            var storedBytes = new byte[HashLength * 2];
            if (!Convert.TryFromBase64String(hash, storedBytes, out var bytesWritten) || bytesWritten != HashLength)
                return false;

            string newHash = HashPassword(password, salt);
            return CryptographicOperations.FixedTimeEquals(
                storedBytes.AsSpan(0, bytesWritten),
                Convert.FromBase64String(newHash)
            );
        }

        public byte[] GenerateSalt()
        {
            var salt = new byte[32];
            using var rng = RandomNumberGenerator.Create();
            rng.GetBytes(salt);
            return salt;
        }
    }
}
