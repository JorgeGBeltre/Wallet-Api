using Microsoft.Extensions.Configuration;
using System.Security.Cryptography;
using System.Text;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;

namespace WalletApp.Application.Services;

public class CardService : ICardService
{
    private readonly ICardRepository _cardRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPaymentMethodRepository? _paymentMethodRepository;

    public CardService(
        ICardRepository cardRepository,
        IUnitOfWork unitOfWork,
        IPaymentMethodRepository? paymentMethodRepository = null)
    {
        _cardRepository = cardRepository;
        _unitOfWork = unitOfWork;
        _paymentMethodRepository = paymentMethodRepository;
    }

    public async Task<CardDto> AddCardAsync(Guid userId, AddCardRequest request)
    {
        var card = await CreateCardEntityAsync(userId, request);
        await _cardRepository.AddAsync(card);
        await _unitOfWork.SaveChangesAsync();
        return MapToDto(card);
    }

    public async Task<CardResponse> AddCardLegacyAsync(Guid userId, AddCardRequest request)
    {
        var card = await CreateCardEntityAsync(userId, request);
        await _cardRepository.AddAsync(card);
        await _unitOfWork.SaveChangesAsync();
        return MapToResponse(card);
    }

    public async Task<IReadOnlyList<CardDto>> GetCardsAsync(Guid userId)
    {
        var cards = await _cardRepository.GetByUserIdAsync(userId);
        return cards.Select(MapToDto).ToList();
    }

    public async Task<IEnumerable<CardResponse>> GetUserCardsAsync(Guid userId)
    {
        var cards = await _cardRepository.GetByUserIdAsync(userId);
        return cards.Select(MapToResponse);
    }

    public async Task<bool> DeleteCardAsync(Guid userId, Guid cardId)
    {
        var card = await _cardRepository.GetByIdAsync(cardId);
        if (card is null || card.UserId != userId) return false;

        var originalToken = card.CardToken;
        bool wasDefault = card.IsDefault;
        card.IsActive = false;
        card.IsDefault = false;
        card.CardToken = $"del_{card.Id:N}";
        _cardRepository.Update(card);

        if (_paymentMethodRepository is not null && !string.IsNullOrWhiteSpace(originalToken))
        {
            var twinMethod = await _paymentMethodRepository.GetByTokenAsync(originalToken);
            if (twinMethod is not null && twinMethod.UserId == userId)
            {
                twinMethod.IsActive = false;
                twinMethod.IsDefault = false;
                twinMethod.PaymentToken = $"del_{twinMethod.Id:N}";
                twinMethod.ProviderPaymentMethodId = null;
                _paymentMethodRepository.Update(twinMethod);
            }
        }

        if (wasDefault)
        {
            var remainingActive = (await _cardRepository.GetByUserIdAsync(userId))
                .FirstOrDefault(c => c.Id != card.Id && c.IsActive);
            if (remainingActive is not null)
            {
                remainingActive.IsDefault = true;
                _cardRepository.Update(remainingActive);
            }
        }

        await _unitOfWork.SaveChangesAsync();
        return true;
    }

    public async Task<bool> SetDefaultCardAsync(Guid userId, Guid cardId)
    {
        var card = await _cardRepository.GetByIdAsync(cardId);
        if (card is null || card.UserId != userId) return false;

        await _cardRepository.ClearDefaultAsync(userId);
        card.IsDefault = true;
        _cardRepository.Update(card);
        await _unitOfWork.SaveChangesAsync();
        return true;
    }

    private async Task<Card> CreateCardEntityAsync(Guid userId, AddCardRequest request)
    {
        var last4 = !string.IsNullOrWhiteSpace(request.Last4Digits) 
            ? request.Last4Digits 
            : (request.CardToken.Length >= 4 ? request.CardToken[^4..] : "0000");

        var cardToken = !string.IsNullOrWhiteSpace(request.CardToken) 
            ? request.CardToken 
            : GenerateCardToken();

        var existingCards = await _cardRepository.GetByUserIdAsync(userId);
        // PCI-DSS: PAN and CVV are tokenized at the client/processor level.
        // Only non-reversible CardToken and Last4Digits are persisted.
        return new Card
        {
            UserId = userId,
            CardholderName = request.CardholderName,
            Last4Digits = last4,
            CardToken = cardToken,
            ExpirationMonth = request.ExpirationMonth,
            ExpirationYear = request.ExpirationYear,
            CardType = request.CardType.ToUpperInvariant(),
            CardCategory = request.CardCategory.ToUpperInvariant(),
            BillingAddress = request.BillingAddress,
            IsDefault = !existingCards.Any()
        };
    }

    private static CardDto MapToDto(Card card) => new(
        card.Id, card.CardholderName, card.Last4Digits,
        $"**** **** **** {card.Last4Digits}",
        card.ExpirationMonth, card.ExpirationYear,
        card.CardType, card.CardCategory, card.IsDefault, card.CreatedAt);

    private static CardResponse MapToResponse(Card card) => new()
    {
        Id = card.Id,
        CardholderName = card.CardholderName,
        Last4Digits = card.Last4Digits,
        MaskedNumber = $"**** **** **** {card.Last4Digits}",
        ExpirationMonth = card.ExpirationMonth,
        ExpirationYear = card.ExpirationYear,
        CardType = card.CardType,
        CardCategory = card.CardCategory,
        IsDefault = card.IsDefault,
        CreatedAt = card.CreatedAt
    };

    private static string GenerateCardToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(24);
        return "tok_" + Convert.ToHexString(bytes).ToLowerInvariant();
    }
}
