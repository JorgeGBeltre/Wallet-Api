using System;
using System.Security.Cryptography;
using OtpNet;
using WalletApp.Domain.Interfaces;

namespace WalletApp.Infrastructure.Security.Services
{
    /// <summary>
    /// RFC 6238 TOTP implementation backed by Otp.NET, used for authenticator-app
    /// 2FA enrollment (Google Authenticator, Authy, etc).
    /// </summary>
    public class TotpService : ITotpService
    {
        private const int SecretLengthBytes = 20; // 160-bit secret, the RFC 6238 recommended size
        private const int Step = 30; // seconds per code, the standard authenticator-app window
        private const int Digits = 6;

        public string GenerateSecret()
        {
            var bytes = RandomNumberGenerator.GetBytes(SecretLengthBytes);
            return Base32Encoding.ToString(bytes);
        }

        public string BuildOtpAuthUri(string secret, string accountEmail, string issuer)
        {
            var encodedIssuer = Uri.EscapeDataString(issuer);
            var encodedLabel = Uri.EscapeDataString($"{issuer}:{accountEmail}");
            var encodedSecret = Uri.EscapeDataString(secret);

            return $"otpauth://totp/{encodedLabel}?secret={encodedSecret}&issuer={encodedIssuer}" +
                   $"&algorithm=SHA1&digits={Digits}&period={Step}";
        }

        public bool VerifyCode(string secret, string code)
        {
            if (string.IsNullOrWhiteSpace(code))
                return false;

            var keyBytes = Base32Encoding.ToBytes(secret);
            var totp = new Totp(keyBytes, step: Step, totpSize: Digits);

            // Allow one step of drift on either side to tolerate clock skew between
            // the user's device and the server, as recommended by RFC 6238.
            var window = new VerificationWindow(previous: 1, future: 1);
            return totp.VerifyTotp(code, out _, window);
        }
    }
}
