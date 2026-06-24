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
    Task<PayPalOrderResponse> CreateOrderAsync(PayPalCreateOrderRequest request);
    Task<PayPalCaptureResponse> CaptureOrderAsync(PayPalCaptureRequest request);
}
