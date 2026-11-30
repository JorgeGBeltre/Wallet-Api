using FluentValidation;
using MediatR;
using WalletApp.Application.Common;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Remittance.Commands.SendRemittance;

public sealed record SendRemittanceCommand(Guid UserId, RemittanceRequest RemittanceData)
    : IRequest<Result<RemittanceResponse>>, IKycRestrictedRequest;

public sealed class SendRemittanceCommandValidator : AbstractValidator<SendRemittanceCommand>
{
    public SendRemittanceCommandValidator()
    {
        RuleFor(x => x.UserId).NotEmpty().WithMessage("UserId is required.");
        RuleFor(x => x.RemittanceData).NotNull().WithMessage("Remittance payload is required.");

        When(x => x.RemittanceData is not null, () =>
        {
            RuleFor(x => x.RemittanceData.SourceWalletId)
                .NotEmpty().WithMessage("Source wallet ID is required.");

            RuleFor(x => x.RemittanceData.UsdcAmount)
                .GreaterThan(0m).WithMessage("Remittance amount must be greater than zero.")
                .LessThanOrEqualTo(50_000m).WithMessage("Remittance amount exceeds single-transfer limit.");

            RuleFor(x => x.RemittanceData.DestinationPhone)
                .NotEmpty().WithMessage("Destination phone is required.")
                .Matches(@"^\+[1-9]\d{6,14}$").WithMessage("Destination phone must follow international E.164 format.");

            RuleFor(x => x.RemittanceData.OtpCode)
                .NotEmpty().WithMessage("Verification OTP is required.")
                .Matches(@"^\d{6}$").WithMessage("Verification OTP must be a 6-digit code.");
        });
    }
}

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
