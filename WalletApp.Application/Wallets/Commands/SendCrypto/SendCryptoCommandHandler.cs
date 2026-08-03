using MediatR;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Wallets.Commands.SendCrypto;

internal sealed class SendCryptoCommandHandler : IRequestHandler<SendCryptoCommand, Result<SendCryptoResponse>>
{
    private readonly IWalletService _walletService;
    private readonly IAmlService _amlService;
    private readonly IAuditLogRepository _auditLogRepository;
    private readonly IUnitOfWork _unitOfWork;

    public SendCryptoCommandHandler(
        IWalletService walletService,
        IAmlService amlService,
        IAuditLogRepository auditLogRepository,
        IUnitOfWork unitOfWork)
    {
        _walletService = walletService;
        _amlService = amlService;
        _auditLogRepository = auditLogRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result<SendCryptoResponse>> Handle(SendCryptoCommand request, CancellationToken cancellationToken)
    {
        // 1. Validate AML limits and 24h velocity checks
        var amlResult = await _amlService.ValidateTransactionAsync(request.UserId, request.Amount, request.BlockchainNetwork);
        if (amlResult.IsFailure)
        {
            return amlResult.Error;
        }

        var sendRequest = new SendCryptoRequest(
            request.BlockchainNetwork,
            request.ToAddress,
            request.Amount,
            request.OtpCode);

        var response = await _walletService.SendCryptoAsync(request.UserId, sendRequest);

        if (!response.Success)
            return new Error("Crypto.SendFailed", response.ErrorMessage ?? "Send failed.");

        // 2. Log audit entry for crypto transfer
        await _auditLogRepository.AddAsync(new AuditLog
        {
            UserId = request.UserId,
            Action = "CRYPTO_SENT",
            ResourceType = "Wallet",
            ResourceId = request.BlockchainNetwork,
            Metadata = $"Sent {request.Amount} on {request.BlockchainNetwork} to {request.ToAddress}. Tx: {response.TransactionHash}",
            Severity = "INFO",
            CreatedAt = DateTime.UtcNow
        });
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return response;
    }
}
