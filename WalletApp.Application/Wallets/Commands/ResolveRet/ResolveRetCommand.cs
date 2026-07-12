using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Wallets.Commands.ResolveRet;

/// <summary>
/// Resolves a scanned RET to the recipient's wallet address on the requested
/// network. Consumes the RET (single-use) so the same scan can only be resolved once.
/// </summary>
public sealed record ResolveRetCommand(
    Guid RequesterId,
    string Ret,
    string BlockchainNetwork) : IRequest<Result<ResolveRetResponse>>;

internal sealed class ResolveRetCommandHandler
    : IRequestHandler<ResolveRetCommand, Result<ResolveRetResponse>>
{
    private readonly IRetRegistry _retRegistry;
    private readonly IWalletRepository _walletRepository;
    private readonly IUserRepository _userRepository;

    public ResolveRetCommandHandler(
        IRetRegistry retRegistry,
        IWalletRepository walletRepository,
        IUserRepository userRepository)
    {
        _retRegistry = retRegistry;
        _walletRepository = walletRepository;
        _userRepository = userRepository;
    }

    public async Task<Result<ResolveRetResponse>> Handle(
        ResolveRetCommand request, CancellationToken cancellationToken)
    {
        var recipientId = await _retRegistry.ResolveAndConsumeAsync(request.Ret, cancellationToken);
        if (recipientId is null)
            return new Error("Ret.NotFound", "This code has expired or is invalid. Ask the recipient to show a fresh QR.");

        if (recipientId == request.RequesterId)
            return new Error("Ret.SelfTransfer", "You cannot send funds to yourself.");

        var wallet = await _walletRepository.GetPrimaryWalletAsync(recipientId.Value, request.BlockchainNetwork);
        if (wallet is null)
            return new Error("Ret.NoWalletForNetwork", $"The recipient has no {request.BlockchainNetwork} wallet.");

        var recipient = await _userRepository.GetByIdAsync(recipientId.Value);

        return new ResolveRetResponse(
            wallet.PublicAddress,
            wallet.BlockchainNetwork,
            recipient?.FullName ?? "WalletApp user");
    }
}
