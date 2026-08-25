using System;
using System.Threading;
using System.Threading.Tasks;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;
using WalletApp.Application.DTOs;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Interfaces;
using WalletApp.Domain.Models;
using WalletApp.Shared;

namespace WalletApp.Application.Payments.Commands.ProcessPayment;

public sealed record ProcessPaymentCommand(
    Guid UserId,
    CreatePaymentRequest Request,
    string? IdempotencyKey) : IRequest<Result<PaymentResponseDto>>;

public sealed class ProcessPaymentCommandHandler : IRequestHandler<ProcessPaymentCommand, Result<PaymentResponseDto>>
{
    private readonly IPaymentProvider _paymentProvider;
    private readonly IPaymentTransactionRepository _transactionRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<ProcessPaymentCommandHandler> _logger;

    public ProcessPaymentCommandHandler(
        IPaymentProvider paymentProvider,
        IPaymentTransactionRepository transactionRepository,
        IUnitOfWork unitOfWork,
        ILogger<ProcessPaymentCommandHandler> logger)
    {
        _paymentProvider = paymentProvider;
        _transactionRepository = transactionRepository;
        _unitOfWork = unitOfWork;
        _logger = logger;
    }

    public async Task<Result<PaymentResponseDto>> Handle(ProcessPaymentCommand command, CancellationToken cancellationToken)
    {
        var req = command.Request;
        var idempotencyKey = command.IdempotencyKey;

        // 1. Check idempotency if key is present
        if (!string.IsNullOrWhiteSpace(idempotencyKey))
        {
            var existingTx = await _transactionRepository.GetByIdempotencyKeyAsync(idempotencyKey);
            if (existingTx != null)
            {
                _logger.LogInformation("Idempotent payment request detected for key {IdempotencyKey}", idempotencyKey);
                return Result.Create(MapToDto(existingTx));
            }
        }

        var txRef = !string.IsNullOrEmpty(req.OrderId) ? req.OrderId : $"TX-{Guid.NewGuid():N}"[..18].ToUpperInvariant();

        // 2. Initialize PaymentTransaction in Created state
        var transaction = new PaymentTransaction
        {
            UserId = command.UserId,
            TransactionReference = txRef,
            IdempotencyKey = idempotencyKey,
            Amount = req.Amount,
            Currency = req.Currency.ToUpperInvariant(),
            Status = PaymentTransactionStatus.Created,
            Provider = _paymentProvider.ProviderName,
            PaymentToken = req.PaymentToken,
            Description = req.Description
        };

        await _transactionRepository.AddAsync(transaction);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        // 3. Transition to AuthorizationPending
        transaction.TransitionTo(PaymentTransactionStatus.AuthorizationPending);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Processing payment transaction {TxRef} for User {UserId}, Amount: {Amount} {Currency}, Provider: {Provider}",
            transaction.TransactionReference,
            transaction.UserId,
            transaction.Amount,
            transaction.Currency,
            transaction.Provider);

        // 4. Invoke authorized payment gateway
        var authRequest = new PaymentAuthorizationRequest(
            UserId: command.UserId,
            TransactionReference: transaction.TransactionReference,
            IdempotencyKey: idempotencyKey,
            Amount: transaction.Amount,
            Currency: transaction.Currency,
            PaymentToken: req.PaymentToken,
            CustomerId: command.UserId.ToString(),
            Description: req.Description);

        var authResult = await _paymentProvider.AuthorizeAsync(authRequest, cancellationToken);

        if (authResult.IsSuccess)
        {
            transaction.ProviderTransactionId = authResult.ProviderTransactionId;
            transaction.TransitionTo(PaymentTransactionStatus.Completed);
            _logger.LogInformation(
                "Payment transaction {TxRef} completed successfully with ProviderTxId: {ProviderTxId}",
                transaction.TransactionReference,
                transaction.ProviderTransactionId);
        }
        else
        {
            transaction.TransitionTo(PaymentTransactionStatus.Declined, authResult.ErrorMessage ?? "Authorization declined.");
            _logger.LogWarning(
                "Payment transaction {TxRef} declined. Reason: {Reason}",
                transaction.TransactionReference,
                transaction.FailureReason);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Create(MapToDto(transaction));
    }

    private static PaymentResponseDto MapToDto(PaymentTransaction tx)
    {
        return new PaymentResponseDto(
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
    }
}

public sealed class ProcessPaymentCommandValidator : AbstractValidator<ProcessPaymentCommand>
{
    public ProcessPaymentCommandValidator()
    {
        RuleFor(x => x.UserId).NotEmpty().WithMessage("UserId is required.");
        RuleFor(x => x.Request.Amount)
            .GreaterThan(0).WithMessage("Payment amount must be greater than zero.");

        RuleFor(x => x.Request.Currency)
            .NotEmpty().WithMessage("Currency is required.")
            .Length(3).WithMessage("Currency must be a 3-letter ISO code (e.g. USD, EUR).");

        RuleFor(x => x.Request.PaymentToken)
            .NotEmpty().WithMessage("Payment token is required.");
    }
}
