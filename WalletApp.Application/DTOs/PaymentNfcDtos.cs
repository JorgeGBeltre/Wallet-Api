using System;

namespace WalletApp.Application.DTOs;

public class NfcCardDataDto
{
    public string? Scheme { get; set; }
    public string? Aid { get; set; }
    public string? ApplicationLabel { get; set; }
    public string? Pan { get; set; }
    public string? ExpirationMonth { get; set; }
    public string? ExpirationYear { get; set; }
    public string? EmvData { get; set; }
}

public class TokenizeNfcCardRequest
{
    public string? TransactionId { get; set; }
    public string? DeviceId { get; set; }
    public string CardholderName { get; set; } = string.Empty;
    public NfcCardDataDto CardData { get; set; } = new();
    public string? BillingAddress { get; set; }
}

public record TokenizeNfcCardResponse(
    Guid PaymentMethodId,
    string PaymentToken,
    string Provider,
    string Brand,
    string Last4,
    string MaskedNumber,
    string ExpirationMonth,
    string ExpirationYear,
    string CardholderName,
    bool IsDefault,
    DateTime CreatedAt);

public class CreatePaymentRequest
{
    public string? OrderId { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "USD";
    public string PaymentToken { get; set; } = string.Empty;
    public string? Description { get; set; }
}

public record PaymentResponseDto(
    Guid Id,
    string TransactionReference,
    decimal Amount,
    string Currency,
    string Status,
    string Provider,
    string? ProviderTransactionId,
    string? Description,
    string? FailureReason,
    DateTime CreatedAt);

public record PaymentMethodDto(
    Guid Id,
    string CardBrand,
    string Last4,
    string MaskedNumber,
    string ExpirationMonth,
    string ExpirationYear,
    string CardholderName,
    string Provider,
    bool IsDefault,
    DateTime CreatedAt);
