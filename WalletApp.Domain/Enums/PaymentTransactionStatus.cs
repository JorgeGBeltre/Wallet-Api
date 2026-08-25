namespace WalletApp.Domain.Enums;

/// <summary>
/// State machine for external card and payment transactions according to NCF / EMV specification.
/// </summary>
public enum PaymentTransactionStatus
{
    Created = 0,
    NfcDetected = 1,
    CardRead = 2,
    TokenizationPending = 3,
    Tokenized = 4,
    AuthorizationPending = 5,
    Authorized = 6,
    Completed = 7,
    CardReadFailed = 8,
    TokenizationFailed = 9,
    AuthorizationFailed = 10,
    Declined = 11,
    Cancelled = 12,
    Expired = 13,
    NetworkError = 14,
    Failed = 15
}
