using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Kyc.Queries.GetKycStatus;

public sealed record GetKycStatusQuery(Guid UserId) : IRequest<Result<KycStatusResponse>>;

internal sealed class GetKycStatusQueryHandler : IRequestHandler<GetKycStatusQuery, Result<KycStatusResponse>>
{
    private readonly IKycService _kycService;

    public GetKycStatusQueryHandler(IKycService kycService)
    {
        _kycService = kycService;
    }

    public async Task<Result<KycStatusResponse>> Handle(GetKycStatusQuery request, CancellationToken cancellationToken)
    {
        var response = await _kycService.GetKycStatusAsync(request.UserId);
        return Result.Create(response);
    }
}
