using MediatR;
using WalletApp.Application.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Cards.Commands.SetDefaultCard;

public sealed record SetDefaultCardCommand(Guid UserId, Guid CardId) : IRequest<Result>;

internal sealed class SetDefaultCardCommandHandler : IRequestHandler<SetDefaultCardCommand, Result>
{
    private readonly ICardService _cardService;
    public SetDefaultCardCommandHandler(ICardService cardService) => _cardService = cardService;

    public async Task<Result> Handle(SetDefaultCardCommand request, CancellationToken cancellationToken)
    {
        var updated = await _cardService.SetDefaultCardAsync(request.UserId, request.CardId);
        return updated ? Result.Success() : new Error("Card.NotFound", "Card not found or access denied.");
    }
}

