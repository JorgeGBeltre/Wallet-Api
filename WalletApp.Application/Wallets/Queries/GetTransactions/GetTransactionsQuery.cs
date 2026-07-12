using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Wallets.Queries.GetTransactions;

/// <summary>Returns a page of the authenticated user's crypto transaction history.</summary>
public sealed record GetTransactionsQuery(Guid UserId, int Page = 1, int PageSize = 20)
    : IRequest<Result<PagedResult<TransactionDto>>>;

internal sealed class GetTransactionsQueryHandler
    : IRequestHandler<GetTransactionsQuery, Result<PagedResult<TransactionDto>>>
{
    private readonly IWalletService _walletService;

    public GetTransactionsQueryHandler(IWalletService walletService)
    {
        _walletService = walletService;
    }

    public async Task<Result<PagedResult<TransactionDto>>> Handle(
        GetTransactionsQuery request, CancellationToken cancellationToken)
    {
        var transactions = await _walletService.GetTransactionHistoryAsync(
            request.UserId, request.Page, request.PageSize);
        return Result.Success(transactions);
    }
}
