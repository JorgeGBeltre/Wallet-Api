using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.DeFi.Queries.GetYields;

internal sealed class GetYieldsQueryHandler
    : IRequestHandler<GetYieldsQuery, Result<IReadOnlyList<YieldDto>>>
{
    private readonly IYieldFeed _yieldFeed;

    public GetYieldsQueryHandler(IYieldFeed yieldFeed)
    {
        _yieldFeed = yieldFeed;
    }

    public async Task<Result<IReadOnlyList<YieldDto>>> Handle(
        GetYieldsQuery request, CancellationToken cancellationToken)
    {
        var pools = await _yieldFeed.GetTopYieldsAsync(cancellationToken);
        IReadOnlyList<YieldDto> dto = pools
            .Select(p => new YieldDto(p.Project, p.Symbol, p.ApyPercent, p.Chain))
            .ToList();
        return Result.Success(dto);
    }
}
