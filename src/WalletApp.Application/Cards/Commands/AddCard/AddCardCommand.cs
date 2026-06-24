using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using FluentValidation;
using WalletApp.Shared;

namespace WalletApp.Application.Cards.Commands.AddCard;

public sealed record AddCardCommand(Guid UserId, AddCardRequest CardData) : IRequest<Result<CardDto>>;

internal sealed class AddCardCommandHandler : IRequestHandler<AddCardCommand, Result<CardDto>>
{
    private readonly ICardService _cardService;
    public AddCardCommandHandler(ICardService cardService) => _cardService = cardService;

    public async Task<Result<CardDto>> Handle(AddCardCommand request, CancellationToken cancellationToken)
    {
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

        RuleFor(x => x.CardData.CardNumber)
            .NotEmpty().WithMessage("Card number is required.")
            .CreditCard().WithMessage("Invalid card number.");

        RuleFor(x => x.CardData.Cvv)
            .NotEmpty().WithMessage("CVV is required.")
            .Matches(@"^\d{3,4}$").WithMessage("CVV must be 3 or 4 digits.");

        RuleFor(x => x.CardData.ExpirationMonth)
            .NotEmpty().WithMessage("Expiration month is required.")
            .Matches(@"^(0[1-9]|1[0-2])$").WithMessage("Expiration month must be MM format (01-12).");

        RuleFor(x => x.CardData.ExpirationYear)
            .NotEmpty().WithMessage("Expiration year is required.")
            .Matches(@"^\d{4}$").WithMessage("Expiration year must be YYYY format.");
    }
}
