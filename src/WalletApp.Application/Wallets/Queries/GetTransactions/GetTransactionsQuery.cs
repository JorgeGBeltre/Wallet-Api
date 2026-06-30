using System.Collections.Generic;
using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Wallets.Queries.GetTransactions;

/// <summary>Returns the authenticated user's crypto transaction history.</summary>
public sealed record GetTransactionsQuery(Guid UserId) : IRequest<Result<IEnumerable<TransactionDto>>>;

internal sealed class GetTransactionsQueryHandler
    : IRequestHandler<GetTransactionsQuery, Result<IEnumerable<TransactionDto>>>
{
    private readonly IWalletService _walletService;

    public GetTransactionsQueryHandler(IWalletService walletService)
    {
        _walletService = walletService;
    }

    public async Task<Result<IEnumerable<TransactionDto>>> Handle(
        GetTransactionsQuery request, CancellationToken cancellationToken)
    {
        var transactions = await _walletService.GetTransactionHistoryAsync(request.UserId);
        return Result.Success(transactions);
    }
}
