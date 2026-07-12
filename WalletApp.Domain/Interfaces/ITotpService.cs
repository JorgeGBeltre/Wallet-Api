namespace WalletApp.Domain.Interfaces
{
    /// <summary>
    /// RFC 6238 Time-based One-Time Password support for authenticator-app 2FA
    /// enrollment (Google Authenticator, Authy, etc). Distinct from <see cref="IOtpService"/>,
    /// which issues short-lived codes delivered via email/SMS for one-off actions.
    /// </summary>
    public interface ITotpService
    {
        /// <summary>Generates a new random Base32-encoded TOTP secret.</summary>
        string GenerateSecret();

        /// <summary>Builds an otpauth:// URI suitable for rendering as a QR code in an authenticator app.</summary>
        string BuildOtpAuthUri(string secret, string accountEmail, string issuer);

        /// <summary>Verifies a 6-digit code against the given Base32 secret, allowing for clock drift.</summary>
        bool VerifyCode(string secret, string code);
    }
}
