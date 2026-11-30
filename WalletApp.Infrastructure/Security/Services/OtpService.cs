using System;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Interfaces;

namespace WalletApp.Infrastructure.Security.Services
{
    public class OtpService : IOtpService
    {
        private static readonly ConcurrentDictionary<string, SemaphoreSlim> s_locks = new();
        private readonly IOtpCodeRepository _otpRepository;

        public OtpService(IOtpCodeRepository otpRepository)
        {
            _otpRepository = otpRepository;
        }

        public async Task<string> GenerateOtpAsync(Guid userId, OtpPurpose purpose, string? ipAddress = null)
        {
            var gateKey = $"{userId:N}:{purpose}";
            var gate = s_locks.GetOrAdd(gateKey, _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync();
            try
            {
                // 1. Invalidate any previous active OTP for this purpose
                var existingOtp = await _otpRepository.GetActiveOtpAsync(userId, purpose);
                if (existingOtp != null)
                {
                    existingOtp.UsedAt = DateTime.UtcNow;
                    _otpRepository.Update(existingOtp);
                }

                // 2. Generate a secure 6-digit numeric code
                string plainCode = GenerateSecure6DigitCode();

                // 3. Hash the code using BCrypt
                string codeHash = BCrypt.Net.BCrypt.HashPassword(plainCode);

                // 4. Create new OTP record (60 seconds for verification, 5 mins for resets)
                var ttlSeconds = (purpose == OtpPurpose.EmailVerification || purpose == OtpPurpose.PhoneVerification || purpose == OtpPurpose.AccountActivation)
                    ? 60
                    : 300;

                var otpCode = new OtpCode
                {
                    UserId = userId,
                    CodeHash = codeHash,
                    Purpose = purpose,
                    ExpiresAt = DateTime.UtcNow.AddSeconds(ttlSeconds),
                    Attempts = 0,
                    MaxAttempts = 3,
                    IpAddress = ipAddress
                };

                await _otpRepository.AddAsync(otpCode);
                await _otpRepository.SaveChangesAsync();

                return plainCode;
            }
            finally
            {
                gate.Release();
            }
        }

        public async Task<bool> VerifyOtpAsync(Guid userId, OtpPurpose purpose, string code)
        {
            if (userId == Guid.Empty || string.IsNullOrWhiteSpace(code))
                return false;

            var gateKey = $"{userId:N}:{purpose}";
            var gate = s_locks.GetOrAdd(gateKey, _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync();
            try
            {
                var otp = await _otpRepository.GetActiveOtpAsync(userId, purpose);
                if (otp == null || otp.UsedAt.HasValue || otp.ExpiresAt <= DateTime.UtcNow)
                {
                    return false;
                }

                if (otp.Attempts >= otp.MaxAttempts)
                {
                    return false;
                }

                //Serialized per (userId, purpose) so concurrent attempts cannot replay a single-use OTP or lose attempt increments
                otp.Attempts++;

                bool isValid = BCrypt.Net.BCrypt.Verify(code, otp.CodeHash);
                if (isValid)
                {
                    otp.UsedAt = DateTime.UtcNow;
                }

                _otpRepository.Update(otp);
                await _otpRepository.SaveChangesAsync();
                return isValid;
            }
            finally
            {
                gate.Release();
            }
        }

        private string GenerateSecure6DigitCode()
        {
            int number = RandomNumberGenerator.GetInt32(100000, 1000000);
            return number.ToString("D6");
        }
    }
}
