using FluentValidation;
using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Kyc.Commands.SubmitKyc;

public sealed record SubmitKycCommand(Guid UserId, KycSubmitRequest KycData) : IRequest<Result<KycStatusResponse>>;

public sealed class SubmitKycCommandValidator : AbstractValidator<SubmitKycCommand>
{
    public SubmitKycCommandValidator()
    {
        RuleFor(x => x.KycData)
            .NotNull().WithMessage("KYC payload is required.");

        When(x => x.KycData is not null, () =>
        {
            RuleFor(x => x.KycData.DocumentType)
                .NotEmpty().WithMessage("Document type is required.")
                .MaximumLength(50).WithMessage("Document type must not exceed 50 characters.");

            RuleFor(x => x.KycData.DocumentNumber)
                .NotEmpty().WithMessage("Document number is required.")
                .MinimumLength(4).WithMessage("Document number must be at least 4 characters.")
                .MaximumLength(64).WithMessage("Document number must not exceed 64 characters.")
                .Matches(@"^[A-Za-z0-9\-\s]{4,64}$").WithMessage("Document number contains invalid characters.");
        });
    }
}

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
