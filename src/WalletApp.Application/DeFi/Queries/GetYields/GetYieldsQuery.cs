using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Shared;

namespace WalletApp.Application.DeFi.Queries.GetYields;

public sealed record GetYieldsQuery() : IRequest<Result<IReadOnlyList<YieldDto>>>;
