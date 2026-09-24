using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Payments.Queries.GetPaymentById;

public sealed record GetPaymentByIdQuery(Guid UserId, Guid PaymentId, bool IsAdmin = false) : IRequest<Result<PaymentResponseDto>>;

internal sealed class GetPaymentByIdQueryHandler : IRequestHandler<GetPaymentByIdQuery, Result<PaymentResponseDto>>
{
    private readonly IPaymentTransactionRepository _transactionRepository;

    public GetPaymentByIdQueryHandler(IPaymentTransactionRepository transactionRepository)
    {
        _transactionRepository = transactionRepository;
    }

    public async Task<Result<PaymentResponseDto>> Handle(GetPaymentByIdQuery request, CancellationToken cancellationToken)
    {
        var tx = await _transactionRepository.GetByIdAsync(request.PaymentId);
        if (tx == null || (tx.UserId != request.UserId && !request.IsAdmin))
        {
            return Result.Failure<PaymentResponseDto>(new Error("Payment.NotFound", $"Payment with ID {request.PaymentId} was not found."));
        }

        var dto = new PaymentResponseDto(
            Id: tx.Id,
            TransactionReference: tx.TransactionReference,
            Amount: tx.Amount,
            Currency: tx.Currency,
            Status: tx.Status.ToString().ToUpperInvariant(),
            Provider: tx.Provider,
            ProviderTransactionId: tx.ProviderTransactionId,
            Description: tx.Description,
            FailureReason: tx.FailureReason,
            CreatedAt: tx.CreatedAt);

        return Result.Create(dto);
    }
}
