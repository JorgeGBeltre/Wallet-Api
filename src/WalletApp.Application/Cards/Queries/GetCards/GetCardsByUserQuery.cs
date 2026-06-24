using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Cards.Queries.GetCards;

public sealed record GetCardsByUserQuery(Guid UserId) : IRequest<Result<IReadOnlyList<CardDto>>>;

internal sealed class GetCardsByUserQueryHandler
    : IRequestHandler<GetCardsByUserQuery, Result<IReadOnlyList<CardDto>>>
{
    private readonly ICardService _cardService;

    public GetCardsByUserQueryHandler(ICardService cardService)
    {
        _cardService = cardService;
    }

    public async Task<Result<IReadOnlyList<CardDto>>> Handle(
        GetCardsByUserQuery request, CancellationToken cancellationToken)
    {
        var cards = await _cardService.GetCardsAsync(request.UserId);
        return Result.Create<IReadOnlyList<CardDto>>(cards);
    }
}
