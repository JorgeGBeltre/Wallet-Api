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
    private readonly ICardRepository? _cardRepository;

    public DeletePaymentMethodCommandHandler(
        IPaymentMethodRepository paymentMethodRepository,
        IUnitOfWork unitOfWork,
        ICardRepository? cardRepository = null)
    {
        _paymentMethodRepository = paymentMethodRepository;
        _unitOfWork = unitOfWork;
        _cardRepository = cardRepository;
    }

    public async Task<Result<bool>> Handle(DeletePaymentMethodCommand request, CancellationToken cancellationToken)
    {
        var method = await _paymentMethodRepository.GetByIdAsync(request.PaymentMethodId);
        if (method == null || method.UserId != request.UserId)
        {
            return Result.Failure<bool>(new Error("PaymentMethod.NotFound", $"Payment method with ID {request.PaymentMethodId} not found."));
        }

        var originalToken = method.PaymentToken;
        method.IsActive = false;
        method.IsDefault = false;
        method.PaymentToken = $"del_{method.Id:N}";
        method.ProviderPaymentMethodId = null;
        _paymentMethodRepository.Update(method);

        if (_cardRepository is not null && !string.IsNullOrWhiteSpace(originalToken))
        {
            var twinCard = await _cardRepository.GetByTokenAsync(originalToken);
            if (twinCard is not null && twinCard.UserId == request.UserId)
            {
                twinCard.IsActive = false;
                twinCard.IsDefault = false;
                twinCard.CardToken = $"del_{twinCard.Id:N}";
                _cardRepository.Update(twinCard);
            }
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Create(true);
    }
}
