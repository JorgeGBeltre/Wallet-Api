using MediatR;
using WalletApp.Application.Common;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Remittance.Commands.SendRemittance;

public sealed record SendRemittanceCommand(Guid UserId, RemittanceRequest RemittanceData)
    : IRequest<Result<RemittanceResponse>>, IKycRestrictedRequest;

internal sealed class SendRemittanceCommandHandler
    : IRequestHandler<SendRemittanceCommand, Result<RemittanceResponse>>
{
    private readonly IRemittanceService _remittanceService;

    public SendRemittanceCommandHandler(IRemittanceService remittanceService)
    {
        _remittanceService = remittanceService;
    }

    public async Task<Result<RemittanceResponse>> Handle(
        SendRemittanceCommand request, CancellationToken cancellationToken)
    {
        var response = await _remittanceService.SendRemittanceAsync(request.UserId, request.RemittanceData);

        if (!response.Success)
            return new Error("Remittance.Failed", response.ErrorMessage ?? "Remittance failed.");

        return response;
    }
}
