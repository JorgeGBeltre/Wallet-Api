using System;

namespace WalletApp.Application.DTOs
{
    public record KycSubmitRequest(
        string DocumentType,
        string DocumentNumber,
        string DocumentFrontBase64,
        string? DocumentBackBase64,
        string SelfieBase64);

    public record KycStatusResponse(
        string Status,
        string? RejectionReason,
        DateTime? VerifiedAt);

    public class KycTokenResponse
    {
        public string SdkToken { get; set; } = string.Empty;
        public string Provider { get; set; } = string.Empty;
    }

    public class KycWebhookPayload
    {
        public string UserId { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string Reason { get; set; } = string.Empty;
        public string Signature { get; set; } = string.Empty;
    }
}
