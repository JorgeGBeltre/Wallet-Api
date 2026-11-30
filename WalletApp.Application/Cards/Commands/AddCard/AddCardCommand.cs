using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Interfaces;
using FluentValidation;
using WalletApp.Shared;

namespace WalletApp.Application.Cards.Commands.AddCard;

public sealed record AddCardCommand(Guid UserId, AddCardRequest CardData) : IRequest<Result<CardDto>>;

internal sealed class AddCardCommandHandler : IRequestHandler<AddCardCommand, Result<CardDto>>
{
    private readonly ICardService _cardService;
    private readonly ICardRepository _cardRepository;

    public AddCardCommandHandler(ICardService cardService, ICardRepository cardRepository)
    {
        _cardService = cardService;
        _cardRepository = cardRepository;
    }

    public async Task<Result<CardDto>> Handle(AddCardCommand request, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(request.CardData.CardToken))
        {
            var existing = await _cardRepository.GetByTokenAsync(request.CardData.CardToken);
            if (existing is not null)
                return Result.Failure<CardDto>(new Error("Card.AlreadyExists", "This payment method token is already registered."));
        }

        var card = await _cardService.AddCardAsync(request.UserId, request.CardData);
        return Result.Create(card);
    }
}

public sealed class AddCardCommandValidator : AbstractValidator<AddCardCommand>
{
    public AddCardCommandValidator()
    {
        RuleFor(x => x.CardData.CardholderName)
            .NotEmpty().WithMessage("Cardholder name is required.")
            .MaximumLength(200).WithMessage("Cardholder name must not exceed 200 characters.");

        RuleFor(x => x.CardData.CardToken)
            .NotEmpty().WithMessage("Card token is required.")
            .MaximumLength(64).WithMessage("Card token must not exceed 64 characters.");

        RuleFor(x => x.CardData.Last4Digits)
            .NotEmpty().WithMessage("Last 4 digits are required.")
            .Matches(@"^\d{4}$").WithMessage("Last 4 digits must be 4 numeric digits.");

        RuleFor(x => x.CardData.ExpirationMonth)
            .NotEmpty().WithMessage("Expiration month is required.")
            .Matches(@"^(0[1-9]|1[0-2])$").WithMessage("Expiration month must be MM format (01-12).");

        RuleFor(x => x.CardData.ExpirationYear)
            .NotEmpty().WithMessage("Expiration year is required.")
            .Matches(@"^\d{4}$").WithMessage("Expiration year must be YYYY format.");
    }
}
