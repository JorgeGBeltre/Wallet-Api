using System;
using WalletApp.Domain.Enums;

namespace WalletApp.Domain.Models;

public record CardTokenizationRequest(
    Guid UserId,
    string? CardholderName,
    string? Pan,
    string? ExpirationMonth,
    string? ExpirationYear,
    string? Scheme,
    string? Aid,
    string? ApplicationLabel,
    string? EmvData,
    string? DeviceId,
    string? ClientIp);

public record PaymentTokenResult(
    bool IsSuccess,
    string PaymentToken,
    string Provider,
    string Brand,
    string Last4,
    string ExpirationMonth,
    string ExpirationYear,
    string? ProviderCustomerId = null,
    string? ProviderPaymentMethodId = null,
    string? ErrorCode = null,
    string? ErrorMessage = null);

public record PaymentAuthorizationRequest(
    Guid UserId,
    string TransactionReference,
    string? IdempotencyKey,
    decimal Amount,
    string Currency,
    string PaymentToken,
    string? CustomerId,
    string? Description);

public record PaymentAuthorizationResult(
    bool IsSuccess,
    string TransactionReference,
    string? ProviderTransactionId,
    decimal Amount,
    string Currency,
    PaymentTransactionStatus Status,
    string Provider,
    string? ErrorCode = null,
    string? ErrorMessage = null);

public record PaymentCaptureRequest(
    string ProviderTransactionId,
    decimal Amount,
    string Currency);

public record PaymentCaptureResult(
    bool IsSuccess,
    string ProviderTransactionId,
    string? CaptureId,
    PaymentTransactionStatus Status,
    string? ErrorMessage = null);

public record PaymentCancelResult(
    bool IsSuccess,
    string ProviderTransactionId,
    PaymentTransactionStatus Status,
    string? ErrorMessage = null);

public record PaymentStatusResult(
    string TransactionReference,
    string? ProviderTransactionId,
    decimal Amount,
    string Currency,
    PaymentTransactionStatus Status,
    string Provider,
    DateTime CreatedAt,
    string? FailureReason = null);
