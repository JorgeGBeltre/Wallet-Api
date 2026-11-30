using System;
using System.Threading;
using System.Threading.Tasks;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;
using WalletApp.Application.DTOs;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;
using WalletApp.Domain.Models;
using WalletApp.Shared;

namespace WalletApp.Application.Payments.Commands.TokenizeNfcCard;

public sealed record TokenizeNfcCardCommand(
    Guid UserId,
    TokenizeNfcCardRequest Request,
    string? ClientIp) : IRequest<Result<TokenizeNfcCardResponse>>;

public sealed class TokenizeNfcCardCommandHandler : IRequestHandler<TokenizeNfcCardCommand, Result<TokenizeNfcCardResponse>>
{
    private readonly ITokenizationService _tokenizationService;
    private readonly IPaymentMethodRepository _paymentMethodRepository;
    private readonly ICardRepository _cardRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<TokenizeNfcCardCommandHandler> _logger;

    public TokenizeNfcCardCommandHandler(
        ITokenizationService tokenizationService,
        IPaymentMethodRepository paymentMethodRepository,
        ICardRepository cardRepository,
        IUnitOfWork unitOfWork,
        ILogger<TokenizeNfcCardCommandHandler> logger)
    {
        _tokenizationService = tokenizationService;
        _paymentMethodRepository = paymentMethodRepository;
        _cardRepository = cardRepository;
        _unitOfWork = unitOfWork;
        _logger = logger;
    }

    public async Task<Result<TokenizeNfcCardResponse>> Handle(TokenizeNfcCardCommand command, CancellationToken cancellationToken)
    {
        var req = command.Request;
        var cardData = req.CardData;

        // Structured logging masking PAN (never log full PAN, CVV, or raw APDU dumps)
        var maskedPan = !string.IsNullOrEmpty(cardData.Pan) && cardData.Pan.Length >= 4
            ? new string('*', Math.Max(0, cardData.Pan.Length - 4)) + cardData.Pan[^4..]
            : "****";

        _logger.LogInformation(
            "Initiating NFC card tokenization for User {UserId}, Brand: {Brand}, MaskedPAN: {MaskedPan}",
            command.UserId,
            cardData.Scheme ?? "Unknown",
            maskedPan);

        var tokenizationReq = new CardTokenizationRequest(
            UserId: command.UserId,
            CardholderName: req.CardholderName,
            Pan: cardData.Pan,
            ExpirationMonth: cardData.ExpirationMonth,
            ExpirationYear: cardData.ExpirationYear,
            Scheme: cardData.Scheme,
            Aid: cardData.Aid,
            ApplicationLabel: cardData.ApplicationLabel,
            EmvData: cardData.EmvData,
            DeviceId: req.DeviceId,
            ClientIp: command.ClientIp);

        var tokenResult = await _tokenizationService.TokenizeAsync(tokenizationReq, cancellationToken);

        if (!tokenResult.IsSuccess)
        {
            _logger.LogWarning("NFC card tokenization failed for User {UserId}: {Error}", command.UserId, tokenResult.ErrorMessage);
            return Result.Failure<TokenizeNfcCardResponse>(new Error("Tokenization.Failed", tokenResult.ErrorMessage ?? "Card tokenization failed."));
        }

        var existingMethod = await _paymentMethodRepository.GetByTokenAsync(tokenResult.PaymentToken);
        var existingCard = await _cardRepository.GetByTokenAsync(tokenResult.PaymentToken);
        if (existingMethod is not null || existingCard is not null)
        {
            return Result.Failure<TokenizeNfcCardResponse>(new Error("Card.AlreadyExists", "This payment method token is already registered."));
        }

        // Store payment method entity (PCI-DSS: Only non-sensitive token, brand, last4, exp)
        var paymentMethod = new PaymentMethod
        {
            UserId = command.UserId,
            PaymentToken = tokenResult.PaymentToken,
            CardBrand = tokenResult.Brand,
            Last4 = tokenResult.Last4,
            ExpirationMonth = tokenResult.ExpirationMonth,
            ExpirationYear = tokenResult.ExpirationYear,
            CardholderName = req.CardholderName,
            Provider = tokenResult.Provider,
            ProviderCustomerId = tokenResult.ProviderCustomerId,
            ProviderPaymentMethodId = tokenResult.ProviderPaymentMethodId,
            IsDefault = false,
            IsActive = true
        };

        await _paymentMethodRepository.AddAsync(paymentMethod);

        // Also sync to existing Card repository for backward-compatible wallet view
        var legacyCard = new Card
        {
            UserId = command.UserId,
            CardholderName = req.CardholderName,
            Last4Digits = tokenResult.Last4,
            CardToken = tokenResult.PaymentToken,
            ExpirationMonth = tokenResult.ExpirationMonth,
            ExpirationYear = tokenResult.ExpirationYear,
            CardType = tokenResult.Brand.ToUpperInvariant(),
            CardCategory = "DEBIT",
            BillingAddress = req.BillingAddress ?? string.Empty,
            IsDefault = false,
            IsActive = true
        };

        await _cardRepository.AddAsync(legacyCard);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "NFC Card tokenized successfully. MethodId: {MethodId}, Brand: {Brand}, Last4: {Last4}",
            paymentMethod.Id,
            paymentMethod.CardBrand,
            paymentMethod.Last4);

        var response = new TokenizeNfcCardResponse(
            PaymentMethodId: paymentMethod.Id,
            PaymentToken: paymentMethod.PaymentToken,
            Provider: paymentMethod.Provider,
            Brand: paymentMethod.CardBrand,
            Last4: paymentMethod.Last4,
            MaskedNumber: $"**** **** **** {paymentMethod.Last4}",
            ExpirationMonth: paymentMethod.ExpirationMonth,
            ExpirationYear: paymentMethod.ExpirationYear,
            CardholderName: paymentMethod.CardholderName,
            IsDefault: paymentMethod.IsDefault,
            CreatedAt: paymentMethod.CreatedAt);

        return Result.Create(response);
    }
}

public sealed class TokenizeNfcCardCommandValidator : AbstractValidator<TokenizeNfcCardCommand>
{
    public TokenizeNfcCardCommandValidator()
    {
        RuleFor(x => x.UserId).NotEmpty().WithMessage("UserId is required.");
        RuleFor(x => x.Request).NotNull().WithMessage("Request payload is required.");
        RuleFor(x => x.Request.CardholderName)
            .NotEmpty().WithMessage("Cardholder name is required.")
            .MaximumLength(150).WithMessage("Cardholder name must not exceed 150 characters.");

        RuleFor(x => x.Request.CardData)
            .NotNull().WithMessage("Card data is required.");

        RuleFor(x => x.Request.CardData.Pan)
            .NotEmpty().WithMessage("PAN is required for tokenization.")
            .Matches(@"^\d{13,19}$").WithMessage("PAN must be between 13 and 19 numeric digits.");

        RuleFor(x => x.Request.CardData.ExpirationMonth)
            .NotEmpty().WithMessage("Expiration month is required.")
            .Matches(@"^(0[1-9]|1[0-2])$").WithMessage("Expiration month must be MM format (01-12).");

        RuleFor(x => x.Request.CardData.ExpirationYear)
            .NotEmpty().WithMessage("Expiration year is required.")
            .Matches(@"^\d{2,4}$").WithMessage("Expiration year must be numeric format (YY or YYYY).");
    }
}
