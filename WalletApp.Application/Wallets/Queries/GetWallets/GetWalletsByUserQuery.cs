using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Shared;

namespace WalletApp.Application.Wallets.Queries.GetWallets;

public sealed record GetWalletsByUserQuery(Guid UserId) : IRequest<Result<IReadOnlyList<WalletDto>>>;
