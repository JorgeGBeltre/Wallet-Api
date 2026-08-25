using System;

namespace WalletApp.Application.DTOs
{
    public record RegisterRequest(string Email, string Phone, string FullName, string Password);
    
    public record ActivateRequest(string Email, string Code);
    
    public record LoginRequest(string Email, string Password);
    
    public record GoogleLoginRequest(string IdToken);
    
    public record ForgotPasswordRequest(string Email);
    
    public record ResetPasswordRequest(string Email, string Code, string NewPassword);
    
    public record RefreshTokenRequest(string AccessToken, string RefreshToken);
    
    public record AuthResponse(
        bool Success,
        string? AccessToken,
        string? RefreshToken,
        string? Email,
        string? FullName,
        string? ErrorMessage,
        Guid? UserId = null,
        string? KycStatus = null,
        bool RequiresTwoFactor = false,
        string? AccountStatus = null,
        bool OnboardingRequired = false,
        string? NextStep = null,
        bool EmailVerified = false,
        bool PhoneVerified = false,
        bool TermsAccepted = false,
        bool WalletActivated = false,
        string? SignupSessionToken = null
    );

    /// <summary>Returned when a user starts 2FA enrollment — the secret and QR-code URI to show once.</summary>
    public record TwoFactorSetupResponse(string Secret, string OtpauthUri);

    /// <summary>Generic acknowledgement for 2FA verify/disable actions.</summary>
    public record TwoFactorStatusResponse(bool TotpEnabled);
}
