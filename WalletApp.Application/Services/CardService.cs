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
    private readonly string _encryptionKey;

    public CardService(ICardRepository cardRepository, IUnitOfWork unitOfWork, IConfiguration config)
    {
        _cardRepository = cardRepository;
        _unitOfWork = unitOfWork;
        _encryptionKey = config["Encryption:CardKey"] ?? "DefaultDevKey32BytesLong12345678";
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

        card.IsActive = false;
        _cardRepository.Update(card);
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
        var last4 = request.CardNumber.Length >= 4 ? request.CardNumber[^4..] : request.CardNumber;
        var existingCards = await _cardRepository.GetByUserIdAsync(userId);
        // PCI-DSS: the CVV (request.Cvv) is used transiently for the initial authorization
        // only and is deliberately never encrypted nor persisted. A random card token is
        // generated to reference the stored instrument.
        return new Card
        {
            UserId = userId,
            CardholderName = request.CardholderName,
            Last4Digits = last4,
            EncryptedCardNumber = EncryptAes(request.CardNumber),
            CardToken = GenerateCardToken(),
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

    private string EncryptAes(string plainText)
    {
        using var aes = Aes.Create();
        aes.Key = Encoding.UTF8.GetBytes(_encryptionKey.PadRight(32)[..32]);
        aes.GenerateIV();
        using var encryptor = aes.CreateEncryptor();
        var bytes = Encoding.UTF8.GetBytes(plainText);
        var encrypted = encryptor.TransformFinalBlock(bytes, 0, bytes.Length);
        return Convert.ToBase64String(aes.IV) + ":" + Convert.ToBase64String(encrypted);
    }
}
