using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Kyc.Queries.GetKycToken;

public sealed record GetKycTokenQuery(Guid UserId) : IRequest<Result<KycTokenResponse>>;

internal sealed class GetKycTokenQueryHandler : IRequestHandler<GetKycTokenQuery, Result<KycTokenResponse>>
{
    private readonly IKycService _kycService;

    public GetKycTokenQueryHandler(IKycService kycService)
    {
        _kycService = kycService;
    }

    public async Task<Result<KycTokenResponse>> Handle(GetKycTokenQuery request, CancellationToken cancellationToken)
    {
        return await _kycService.GenerateSdkTokenAsync(request.UserId);
    }
}
