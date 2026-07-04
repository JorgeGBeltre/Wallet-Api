using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Wallets.Queries.GetPrices;

internal sealed class GetPricesQueryHandler
    : IRequestHandler<GetPricesQuery, Result<IReadOnlyList<PriceDto>>>
{
    private readonly IPriceOracle _priceOracle;

    public GetPricesQueryHandler(IPriceOracle priceOracle)
    {
        _priceOracle = priceOracle;
    }

    public async Task<Result<IReadOnlyList<PriceDto>>> Handle(
        GetPricesQuery request, CancellationToken cancellationToken)
    {
        var prices = await _priceOracle.GetUsdPricesAsync(cancellationToken);
        IReadOnlyList<PriceDto> dto = prices.Select(kv => new PriceDto(kv.Key, kv.Value)).ToList();
        return Result.Success(dto);
    }
}
