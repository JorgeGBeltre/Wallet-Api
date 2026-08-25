using System;
using System.Security.Cryptography;
using System.Threading.Tasks;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Interfaces;

namespace WalletApp.Infrastructure.Security.Services
{
    public class OtpService : IOtpService
    {
        private readonly IOtpCodeRepository _otpRepository;

        public OtpService(IOtpCodeRepository otpRepository)
        {
            _otpRepository = otpRepository;
        }

        public async Task<string> GenerateOtpAsync(Guid userId, OtpPurpose purpose, string? ipAddress = null)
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

        public async Task<bool> VerifyOtpAsync(Guid userId, OtpPurpose purpose, string code)
        {
            var otp = await _otpRepository.GetActiveOtpAsync(userId, purpose);
            if (otp == null)
            {
                return false;
            }

            if (otp.Attempts >= otp.MaxAttempts)
            {
                return false;
            }

            // Verify with BCrypt
            bool isValid = BCrypt.Net.BCrypt.Verify(code, otp.CodeHash);

            if (isValid)
            {
                otp.UsedAt = DateTime.UtcNow;
                _otpRepository.Update(otp);
                await _otpRepository.SaveChangesAsync();
                return true;
            }
            else
            {
                otp.Attempts++;
                _otpRepository.Update(otp);
                await _otpRepository.SaveChangesAsync();
                return false;
            }
        }

        private string GenerateSecure6DigitCode()
        {
            int number = RandomNumberGenerator.GetInt32(100000, 1000000);
            return number.ToString("D6");
        }
    }
}
