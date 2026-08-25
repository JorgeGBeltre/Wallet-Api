using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.PaymentMethods.Commands.DeletePaymentMethod;

public sealed record DeletePaymentMethodCommand(Guid UserId, Guid PaymentMethodId) : IRequest<Result<bool>>;

internal sealed class DeletePaymentMethodCommandHandler : IRequestHandler<DeletePaymentMethodCommand, Result<bool>>
{
    private readonly IPaymentMethodRepository _paymentMethodRepository;
    private readonly IUnitOfWork _unitOfWork;

    public DeletePaymentMethodCommandHandler(
        IPaymentMethodRepository paymentMethodRepository,
        IUnitOfWork unitOfWork)
    {
        _paymentMethodRepository = paymentMethodRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result<bool>> Handle(DeletePaymentMethodCommand request, CancellationToken cancellationToken)
    {
        var method = await _paymentMethodRepository.GetByIdAsync(request.PaymentMethodId);
        if (method == null || method.UserId != request.UserId)
        {
            return Result.Failure<bool>(new Error("PaymentMethod.NotFound", $"Payment method with ID {request.PaymentMethodId} not found."));
        }

        method.IsActive = false;
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Create(true);
    }
}
