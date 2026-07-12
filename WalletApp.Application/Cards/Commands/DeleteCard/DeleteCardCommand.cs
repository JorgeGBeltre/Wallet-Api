using MediatR;
using WalletApp.Application.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Cards.Commands.DeleteCard;

public sealed record DeleteCardCommand(Guid UserId, Guid CardId) : IRequest<Result>;

internal sealed class DeleteCardCommandHandler : IRequestHandler<DeleteCardCommand, Result>
{
    private readonly ICardService _cardService;
    public DeleteCardCommandHandler(ICardService cardService) => _cardService = cardService;

    public async Task<Result> Handle(DeleteCardCommand request, CancellationToken cancellationToken)
    {
        var deleted = await _cardService.DeleteCardAsync(request.UserId, request.CardId);
        return deleted ? Result.Success() : new Error("Card.NotFound", "Card not found or access denied.");
    }
}
