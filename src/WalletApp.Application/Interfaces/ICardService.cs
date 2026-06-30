using WalletApp.Application.DTOs;

namespace WalletApp.Application.Interfaces;

public interface ICardService
{
    Task<CardDto> AddCardAsync(Guid userId, AddCardRequest request);
    Task<IReadOnlyList<CardDto>> GetCardsAsync(Guid userId);
    Task<bool> DeleteCardAsync(Guid userId, Guid cardId);
    Task<bool> SetDefaultCardAsync(Guid userId, Guid cardId);
    // Kept for backward compatibility
    Task<CardResponse> AddCardLegacyAsync(Guid userId, AddCardRequest request);
    Task<IEnumerable<CardResponse>> GetUserCardsAsync(Guid userId);
}

public interface IPayPalService
{
    /// <summary>
    /// Creates a PayPal order. <paramref name="userId"/> is stamped on the order as
    /// <c>custom_id</c> so the (unauthenticated) capture webhook can attribute the payment.
    /// </summary>
    Task<PayPalOrderResponse> CreateOrderAsync(Guid userId, PayPalCreateOrderRequest request);
    Task<PayPalCaptureResponse> CaptureOrderAsync(PayPalCaptureRequest request);

    /// <summary>
    /// Parses a raw PayPal webhook body into a ledger action. Returns a credit for
    /// <c>PAYMENT.CAPTURE.COMPLETED</c> and a debit for <c>PAYMENT.CAPTURE.REFUNDED</c> /
    /// <c>PAYMENT.CAPTURE.REVERSED</c>, when the resource carries a valid user <c>custom_id</c>
    /// and positive amount; otherwise <c>null</c> (e.g. denied captures or unrelated events).
    /// </summary>
    PayPalPaymentEvent? ParsePaymentEvent(string rawBody);

    /// <summary>
    /// Verifies a webhook's authenticity using PayPal's asymmetric (certificate-based) scheme
    /// by calling verify-webhook-signature with the transmission headers and the configured
    /// webhook id. Fails closed (returns false) when the webhook id is unconfigured, headers
    /// are missing, or PayPal does not return SUCCESS.
    /// </summary>
    Task<bool> VerifyWebhookSignatureAsync(PayPalWebhookHeaders headers, string rawBody);
}
