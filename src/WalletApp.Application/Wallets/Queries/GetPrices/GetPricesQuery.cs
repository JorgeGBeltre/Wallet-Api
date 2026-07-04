using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Shared;

namespace WalletApp.Application.Wallets.Queries.GetPrices;

public sealed record GetPricesQuery() : IRequest<Result<IReadOnlyList<PriceDto>>>;
