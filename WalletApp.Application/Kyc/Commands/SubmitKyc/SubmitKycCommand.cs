using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Kyc.Commands.SubmitKyc;

public sealed record SubmitKycCommand(Guid UserId, KycSubmitRequest KycData) : IRequest<Result<KycStatusResponse>>;

internal sealed class SubmitKycCommandHandler : IRequestHandler<SubmitKycCommand, Result<KycStatusResponse>>
{
    private readonly IKycService _kycService;

    public SubmitKycCommandHandler(IKycService kycService)
    {
        _kycService = kycService;
    }

    public async Task<Result<KycStatusResponse>> Handle(SubmitKycCommand request, CancellationToken cancellationToken)
    {
        var response = await _kycService.SubmitKycAsync(request.UserId, request.KycData);
        return Result.Create(response);
    }
}
