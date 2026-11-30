using System;
using System.Threading;
using System.Threading.Tasks;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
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
    private readonly IPaymentMethodRepository? _paymentMethodRepository;
    private readonly ICardRepository? _cardRepository;
    private readonly ILedgerService? _ledgerService;

    public ProcessPaymentCommandHandler(
        IPaymentProvider paymentProvider,
        IPaymentTransactionRepository transactionRepository,
        IUnitOfWork unitOfWork,
        ILogger<ProcessPaymentCommandHandler> logger,
        IPaymentMethodRepository? paymentMethodRepository = null,
        ICardRepository? cardRepository = null,
        ILedgerService? ledgerService = null)
    {
        _paymentProvider = paymentProvider;
        _transactionRepository = transactionRepository;
        _unitOfWork = unitOfWork;
        _logger = logger;
        _paymentMethodRepository = paymentMethodRepository;
        _cardRepository = cardRepository;
        _ledgerService = ledgerService;
    }

    public async Task<Result<PaymentResponseDto>> Handle(ProcessPaymentCommand command, CancellationToken cancellationToken)
    {
        var req = command.Request;
        var rawIdempotencyKey = string.IsNullOrWhiteSpace(command.IdempotencyKey)
            ? null
            : command.IdempotencyKey.Trim();
        var scopedIdempotencyKey = rawIdempotencyKey is not null
            ? $"{command.UserId:N}:{rawIdempotencyKey}"
            : null;

        // 1. Check idempotency if key is present (scoped per user, with legacy fallback for same owner)
        if (rawIdempotencyKey is not null)
        {
            var existingTx = await _transactionRepository.GetByIdempotencyKeyAsync(scopedIdempotencyKey!)
                             ?? await _transactionRepository.GetByIdempotencyKeyAsync(rawIdempotencyKey);
            if (existingTx is not null && existingTx.UserId == command.UserId)
            {
                _logger.LogInformation("Idempotent payment request detected for key {IdempotencyKey}", scopedIdempotencyKey);
                return Result.Create(MapToDto(existingTx));
            }
        }

        // 2. Enforce ownership of the payment/card token when repositories are wired
        if (_paymentMethodRepository is not null || _cardRepository is not null)
        {
            var savedMethod = _paymentMethodRepository is not null
                ? await _paymentMethodRepository.GetByTokenAsync(req.PaymentToken)
                : null;
            var savedCard = _cardRepository is not null
                ? await _cardRepository.GetByTokenAsync(req.PaymentToken)
                : null;

            if ((savedMethod is not null && savedMethod.UserId != command.UserId) ||
                (savedCard is not null && savedCard.UserId != command.UserId))
            {
                _logger.LogWarning("User {UserId} attempted to charge foreign payment token.", command.UserId);
                return new Error("Payment.Forbidden", "The specified payment method does not belong to the authenticated user.");
            }

            if (_paymentMethodRepository is not null && _cardRepository is not null &&
                savedMethod is null && savedCard is null)
            {
                return new Error("Payment.MethodNotFound", "Payment method is not registered for this account.");
            }
        }

        string txRef;
        if (!string.IsNullOrWhiteSpace(req.OrderId))
        {
            var rawOrderRef = $"{command.UserId.ToString("N")[..12].ToUpperInvariant()}:{req.OrderId.Trim()}";
            txRef = rawOrderRef.Length > 100 ? rawOrderRef[..100] : rawOrderRef;
        }
        else
        {
            txRef = $"TX-{Guid.NewGuid():N}"[..18].ToUpperInvariant();
        }

        // 3. Initialize PaymentTransaction in Created state
        var transaction = new PaymentTransaction
        {
            UserId = command.UserId,
            TransactionReference = txRef,
            IdempotencyKey = scopedIdempotencyKey,
            Amount = req.Amount,
            Currency = req.Currency.ToUpperInvariant(),
            Status = PaymentTransactionStatus.Created,
            Provider = _paymentProvider.ProviderName,
            PaymentToken = req.PaymentToken,
            Description = req.Description
        };

        await _transactionRepository.AddAsync(transaction);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        // 4. Transition to AuthorizationPending
        transaction.TransitionTo(PaymentTransactionStatus.AuthorizationPending);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Processing payment transaction {TxRef} for User {UserId}, Amount: {Amount} {Currency}, Provider: {Provider}",
            transaction.TransactionReference,
            transaction.UserId,
            transaction.Amount,
            transaction.Currency,
            transaction.Provider);

        // 5. Invoke authorized payment gateway
        var authRequest = new PaymentAuthorizationRequest(
            UserId: command.UserId,
            TransactionReference: transaction.TransactionReference,
            IdempotencyKey: scopedIdempotencyKey,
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
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            // Credit internal user ledger idempotently using ProviderTransactionId so Stripe webhooks never double-credit
            if (_ledgerService is not null)
            {
                var ledgerRef = !string.IsNullOrWhiteSpace(transaction.ProviderTransactionId)
                    ? transaction.ProviderTransactionId
                    : transaction.TransactionReference;

                await _ledgerService.CreditAsync(
                    command.UserId,
                    transaction.Currency,
                    transaction.Amount,
                    "CARD_PAYMENT",
                    ledgerRef,
                    req.Description ?? $"Card payment {transaction.TransactionReference}");
            }

            _logger.LogInformation(
                "Payment transaction {TxRef} completed successfully with ProviderTxId: {ProviderTxId}",
                transaction.TransactionReference,
                transaction.ProviderTransactionId);
        }
        else
        {
            transaction.TransitionTo(PaymentTransactionStatus.Declined, authResult.ErrorMessage ?? "Authorization declined.");
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            _logger.LogWarning(
                "Payment transaction {TxRef} declined. Reason: {Reason}",
                transaction.TransactionReference,
                transaction.FailureReason);
        }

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
            .GreaterThan(0).WithMessage("Payment amount must be greater than zero.")
            .LessThanOrEqualTo(100_000m).WithMessage("Payment amount exceeds maximum single-payment limit.");

        RuleFor(x => x.Request.Currency)
            .NotEmpty().WithMessage("Currency is required.")
            .Length(3).WithMessage("Currency must be a 3-letter ISO code (e.g. USD, EUR).");

        RuleFor(x => x.Request.PaymentToken)
            .NotEmpty().WithMessage("Payment token is required.")
            .MaximumLength(128).WithMessage("Payment token exceeds maximum length.");

        RuleFor(x => x.Request.OrderId)
            .MaximumLength(80)
            .When(x => !string.IsNullOrEmpty(x.Request.OrderId));

        RuleFor(x => x.IdempotencyKey)
            .MaximumLength(64)
            .When(x => !string.IsNullOrEmpty(x.IdempotencyKey));
    }
}
