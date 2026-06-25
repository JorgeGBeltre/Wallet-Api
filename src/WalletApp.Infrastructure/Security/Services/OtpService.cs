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
            // Generate a secure 6-digit numeric code
            string plainCode = GenerateSecure6DigitCode();

            // Hash the code using BCrypt
            string codeHash = BCrypt.Net.BCrypt.HashPassword(plainCode);

            // Create OTP record
            var otpCode = new OtpCode
            {
                UserId = userId,
                CodeHash = codeHash,
                Purpose = purpose,
                ExpiresAt = DateTime.UtcNow.AddMinutes(5), // 5 minutes TTL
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
