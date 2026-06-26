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
        string? KycStatus = null
    );
}
