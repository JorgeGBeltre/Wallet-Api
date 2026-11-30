using System;
using System.Linq;
using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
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
        var peekedRecipientId = await _retRegistry.PeekAsync(request.Ret, cancellationToken);
        if (peekedRecipientId is null)
            return new Error("Ret.NotFound", "This code has expired or is invalid. Ask the recipient to show a fresh QR.");

        if (peekedRecipientId == request.RequesterId)
            return new Error("Ret.SelfTransfer", "You cannot send funds to yourself.");

        var recipient = await _userRepository.GetByIdAsync(peekedRecipientId.Value);
        if (recipient is null || !recipient.IsActive || recipient.IsDeleted)
            return new Error("Ret.RecipientUnavailable", "The recipient account is not active.");

        var wallet = await FindMatchingWalletAsync(peekedRecipientId.Value, request.BlockchainNetwork);
        if (wallet is null)
            return new Error("Ret.NoWalletForNetwork", $"The recipient has no {request.BlockchainNetwork} wallet.");

        var consumedId = await _retRegistry.ResolveAndConsumeAsync(request.Ret, cancellationToken);
        if (consumedId != peekedRecipientId)
            return new Error("Ret.NotFound", "This code has already been used or expired. Ask the recipient to show a fresh QR.");

        return new ResolveRetResponse(
            wallet.PublicAddress,
            wallet.BlockchainNetwork,
            recipient.FullName ?? "WalletApp user");
    }

    private async Task<Wallet?> FindMatchingWalletAsync(Guid userId, string requestedNetwork)
    {
        var direct = await _walletRepository.GetPrimaryWalletAsync(userId, requestedNetwork);
        if (direct is not null)
            return direct;

        var upper = (requestedNetwork ?? string.Empty).Trim().ToUpperInvariant();
        var userWallets = await _walletRepository.GetByUserIdAsync(userId);

        if (upper is "ETH" or "ETH_MAINNET" or "ETH_SEPOLIA" or "USDC_ETH")
        {
            return userWallets.FirstOrDefault(w => w.IsPrimary &&
                (w.BlockchainNetwork.StartsWith("ETH", StringComparison.OrdinalIgnoreCase)));
        }

        if (upper is "SOL" or "SOL_MAINNET" or "SOL_DEVNET" or "USDC_SOL")
        {
            return userWallets.FirstOrDefault(w => w.IsPrimary &&
                (w.BlockchainNetwork.StartsWith("SOL", StringComparison.OrdinalIgnoreCase)));
        }

        if (upper is "BTC" or "BTC_MAINNET" or "BTC_TESTNET")
        {
            return userWallets.FirstOrDefault(w => w.IsPrimary &&
                (w.BlockchainNetwork.StartsWith("BTC", StringComparison.OrdinalIgnoreCase)));
        }

        return null;
    }
}
