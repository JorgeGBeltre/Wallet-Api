using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.Extensions.Logging;
using WalletApp.Application.DTOs;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Payments.Commands.CancelPayment;

public sealed record CancelPaymentCommand(Guid UserId, Guid PaymentId) : IRequest<Result<PaymentResponseDto>>;

internal sealed class CancelPaymentCommandHandler : IRequestHandler<CancelPaymentCommand, Result<PaymentResponseDto>>
{
    private readonly IPaymentTransactionRepository _transactionRepository;
    private readonly IPaymentProvider _paymentProvider;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<CancelPaymentCommandHandler> _logger;

    public CancelPaymentCommandHandler(
        IPaymentTransactionRepository transactionRepository,
        IPaymentProvider paymentProvider,
        IUnitOfWork unitOfWork,
        ILogger<CancelPaymentCommandHandler> logger)
    {
        _transactionRepository = transactionRepository;
        _paymentProvider = paymentProvider;
        _unitOfWork = unitOfWork;
        _logger = logger;
    }

    public async Task<Result<PaymentResponseDto>> Handle(CancelPaymentCommand request, CancellationToken cancellationToken)
    {
        var tx = await _transactionRepository.GetByIdAsync(request.PaymentId);
        if (tx == null || tx.UserId != request.UserId)
        {
            return Result.Failure<PaymentResponseDto>(new Error("Payment.NotFound", $"Payment with ID {request.PaymentId} was not found."));
        }

        if (tx.Status is PaymentTransactionStatus.Completed
            or PaymentTransactionStatus.Cancelled
            or PaymentTransactionStatus.Declined
            or PaymentTransactionStatus.Failed)
        {
            return Result.Failure<PaymentResponseDto>(new Error("Payment.InvalidState", $"Cannot cancel payment in status {tx.Status}."));
        }

        if (!string.IsNullOrEmpty(tx.ProviderTransactionId))
        {
            var cancelResult = await _paymentProvider.CancelAsync(tx.ProviderTransactionId, cancellationToken);
            if (!cancelResult.IsSuccess)
            {
                return Result.Failure<PaymentResponseDto>(new Error(
                    "Payment.CancelFailed",
                    cancelResult.ErrorMessage ?? "Payment gateway rejected cancellation."));
            }
        }

        tx.TransitionTo(PaymentTransactionStatus.Cancelled, "Payment cancelled by user.");
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Payment transaction {PaymentId} cancelled successfully", tx.Id);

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
