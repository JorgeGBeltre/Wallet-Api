using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Wallets.Queries.GetWallets;

internal sealed class GetWalletsByUserQueryHandler
    : IRequestHandler<GetWalletsByUserQuery, Result<IReadOnlyList<WalletDto>>>
{
    private readonly IWalletRepository _walletRepository;

    public GetWalletsByUserQueryHandler(IWalletRepository walletRepository)
    {
        _walletRepository = walletRepository;
    }

    public async Task<Result<IReadOnlyList<WalletDto>>> Handle(
        GetWalletsByUserQuery request, CancellationToken cancellationToken)
    {
        var wallets = await _walletRepository.GetByUserIdAsync(request.UserId);

        var result = wallets.Select(w => new WalletDto(
            w.Id,
            w.WalletName,
            w.PublicAddress,
            w.BlockchainNetwork,
            w.IsPrimary,
            w.DerivationPath ?? string.Empty
        )).ToList();

        return result;
    }
}
