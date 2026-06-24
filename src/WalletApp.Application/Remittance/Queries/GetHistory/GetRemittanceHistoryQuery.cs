using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Remittance.Queries.GetRemittanceHistory;

public sealed record GetRemittanceHistoryQuery(Guid UserId) : IRequest<Result<IReadOnlyList<RemittanceHistoryItem>>>;

internal sealed class GetRemittanceHistoryQueryHandler
    : IRequestHandler<GetRemittanceHistoryQuery, Result<IReadOnlyList<RemittanceHistoryItem>>>
{
    private readonly IRemittanceService _remittanceService;

    public GetRemittanceHistoryQueryHandler(IRemittanceService remittanceService)
    {
        _remittanceService = remittanceService;
    }

    public async Task<Result<IReadOnlyList<RemittanceHistoryItem>>> Handle(
        GetRemittanceHistoryQuery request, CancellationToken cancellationToken)
    {
        var history = await _remittanceService.GetHistoryAsync(request.UserId);
        return Result.Create<IReadOnlyList<RemittanceHistoryItem>>(history);
    }
}
