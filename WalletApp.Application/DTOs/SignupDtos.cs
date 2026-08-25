using System;

namespace WalletApp.Application.DTOs
{
    public sealed record SignupEmailRequest(
        string Email,
        string Password,
        string FullName,
        string? Phone = null);

    public sealed record SignupPhoneRequest(
        string Phone,
        string? FullName = null,
        string? Email = null);

    public sealed record SignupGoogleRequest(
        string IdToken);

    public sealed record SendVerificationOtpRequest(
        string? SessionToken,
        string? Email,
        string? Phone,
        string Purpose); // "EMAIL", "PHONE"

    public sealed record VerifyVerificationOtpRequest(
        string? SessionToken,
        string? Email,
        string? Phone,
        string Purpose, // "EMAIL", "PHONE"
        string Code);

    public sealed record AcceptTermsRequest(
        string? SessionToken,
        string? Email,
        string TermsVersion = "1.0",
        string PrivacyPolicyVersion = "1.0");

    public sealed record CompleteSignupRequest(
        string? SessionToken,
        string? Email);

    public sealed record SignupSessionResponse(
        bool Success,
        string? SessionToken,
        string AccountStatus,
        string NextStep,
        bool EmailVerified,
        bool PhoneVerified,
        bool TermsAccepted,
        bool WalletActivated,
        string? MaskedEmail,
        string? MaskedPhone,
        Guid? UserId = null,
        string? Message = null);

    public sealed record SignupStatusResponse(
        string AccountStatus,
        string NextStep,
        bool EmailVerified,
        bool PhoneVerified,
        bool TermsAccepted,
        bool WalletActivated,
        string? MaskedEmail,
        string? MaskedPhone,
        bool CanActivateWallet);
}
