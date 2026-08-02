using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Wallets.Commands.SwapCrypto;

public sealed record SwapCryptoCommand(
    Guid UserId,
    string FromSymbol,
    string ToSymbol,
    decimal Amount) : IRequest<Result<SwapResponse>>;

internal sealed class SwapCryptoCommandHandler : IRequestHandler<SwapCryptoCommand, Result<SwapResponse>>
{
    private readonly IWalletService _walletService;

    public SwapCryptoCommandHandler(IWalletService walletService)
    {
        _walletService = walletService;
    }

    public async Task<Result<SwapResponse>> Handle(SwapCryptoCommand request, CancellationToken cancellationToken)
    {
        var swapReq = new SwapRequest(request.FromSymbol, request.ToSymbol, request.Amount);
        var response = await _walletService.SwapCryptoAsync(request.UserId, swapReq);

        if (!response.Success)
        {
            return new Error("Swap.Unavailable", response.ErrorMessage ?? "Crypto swap is not available.");
        }

        return Result.Create(response);
    }
}
