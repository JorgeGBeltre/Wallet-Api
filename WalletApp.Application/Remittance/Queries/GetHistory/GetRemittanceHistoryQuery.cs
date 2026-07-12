using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Remittance.Queries.GetRemittanceHistory;

public sealed record GetRemittanceHistoryQuery(Guid UserId, int Page = 1, int PageSize = 20)
    : IRequest<Result<PagedResult<RemittanceHistoryItem>>>;

internal sealed class GetRemittanceHistoryQueryHandler
    : IRequestHandler<GetRemittanceHistoryQuery, Result<PagedResult<RemittanceHistoryItem>>>
{
    private readonly IRemittanceService _remittanceService;

    public GetRemittanceHistoryQueryHandler(IRemittanceService remittanceService)
    {
        _remittanceService = remittanceService;
    }

    public async Task<Result<PagedResult<RemittanceHistoryItem>>> Handle(
        GetRemittanceHistoryQuery request, CancellationToken cancellationToken)
    {
        var history = await _remittanceService.GetHistoryAsync(request.UserId, request.Page, request.PageSize);
        return Result.Create(history);
    }
}
