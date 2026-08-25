namespace WalletApp.Application.Common.Options
{
    public class SignupOptions
    {
        public const string SectionName = "Signup";

        public bool RequireEmailVerification { get; set; } = true;
        public bool RequirePhoneVerification { get; set; } = true;
        public bool RequireGoogleVerification { get; set; } = false;
        public bool RequireEmailVerificationForGoogle { get; set; } = false;
        public bool RequireTermsAcceptance { get; set; } = true;
        public bool RequireKyc { get; set; } = false;
        public int OtpExpirationSeconds { get; set; } = 60;
        public int MaxOtpAttempts { get; set; } = 3;
        public int MaxOtpResendPerMinute { get; set; } = 2;
        public int MaxOtpResendPerHour { get; set; } = 10;
    }
}
