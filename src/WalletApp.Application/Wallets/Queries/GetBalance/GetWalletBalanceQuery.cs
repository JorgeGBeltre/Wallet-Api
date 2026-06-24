using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Wallets.Queries.GetBalance;

public sealed record GetWalletBalanceQuery(Guid UserId) : IRequest<Result<WalletBalanceResponse>>;

internal sealed class GetWalletBalanceQueryHandler
    : IRequestHandler<GetWalletBalanceQuery, Result<WalletBalanceResponse>>
{
    private readonly IWalletService _walletService;

    public GetWalletBalanceQueryHandler(IWalletService walletService)
    {
        _walletService = walletService;
    }

    public async Task<Result<WalletBalanceResponse>> Handle(
        GetWalletBalanceQuery request, CancellationToken cancellationToken)
    {
        var response = await _walletService.GetBalancesAsync(request.UserId);
        return Result.Create(response);
    }
}
