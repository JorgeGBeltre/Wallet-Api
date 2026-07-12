using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Wallets.Commands.SendCrypto;

internal sealed class SendCryptoCommandHandler : IRequestHandler<SendCryptoCommand, Result<SendCryptoResponse>>
{
    private readonly IWalletService _walletService;

    public SendCryptoCommandHandler(IWalletService walletService)
    {
        _walletService = walletService;
    }

    public async Task<Result<SendCryptoResponse>> Handle(SendCryptoCommand request, CancellationToken cancellationToken)
    {
        var sendRequest = new SendCryptoRequest(
            request.BlockchainNetwork,
            request.ToAddress,
            request.Amount,
            request.OtpCode);

        var response = await _walletService.SendCryptoAsync(request.UserId, sendRequest);

        if (!response.Success)
            return new Error("Crypto.SendFailed", response.ErrorMessage ?? "Send failed.");

        return response;
    }
}
