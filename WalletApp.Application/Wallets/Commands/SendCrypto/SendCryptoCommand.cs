using MediatR;
using WalletApp.Application.Common;
using WalletApp.Application.DTOs;
using WalletApp.Shared;

namespace WalletApp.Application.Wallets.Commands.SendCrypto;

public sealed record SendCryptoCommand(
    Guid UserId,
    string BlockchainNetwork,
    string ToAddress,
    decimal Amount,
    string OtpCode,
    string? TokenSymbol = null) : IRequest<Result<SendCryptoResponse>>, IKycRestrictedRequest;
