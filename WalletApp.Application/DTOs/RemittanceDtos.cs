using System;

namespace WalletApp.Application.DTOs
{
    public record RemittanceRequest(
        Guid SourceWalletId,
        string DestinationPhone,
        decimal UsdcAmount,
        string OtpCode);

    public record RemittanceResponse(
        bool Success,
        string? RemittanceReference,
        decimal HtgAmount,
        decimal ExchangeRate,
        string? RedirectUrl,
        string? ErrorMessage);

    public record RemittanceHistoryItem(
        string Reference,
        string Status,
        decimal UsdcAmount,
        decimal HtgAmount,
        string DestinationPhone,
        DateTime CreatedAt,
        DateTime? ConfirmedAt);

    public record RemittanceRateResponse(
        decimal UsdToHtgRate,
        decimal FeePercentage,
        decimal FixedFeeUsd);

    public record SendRemittanceRequest(
        Guid SourceWalletId,
        string DestinationPhone,
        decimal UsdcAmount,
        string OtpCode);

    public record SendRemittanceResponse(
        bool Success,
        string? RemittanceReference,
        decimal HtgAmount,
        decimal ExchangeRate,
        string? RedirectUrl,
        string? ErrorMessage);

    public record RemittanceStatusResponse(
        string Reference,
        string Status,
        decimal UsdcAmount,
        decimal HtgAmount,
        string DestinationPhone,
        DateTime CreatedAt,
        DateTime? ConfirmedAt);

    /// <summary>
    /// MonCash webhook (IPN) notification payload, received after the HMAC signature has
    /// already been verified upstream in the controller.
    /// </summary>
    public class MonCashWebhookPayload
    {
        public string OrderId { get; set; } = string.Empty;
        public string TransactionId { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
    }
}
