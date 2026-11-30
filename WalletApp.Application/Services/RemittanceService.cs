using Microsoft.Extensions.Configuration;
using WalletApp.Application.DTOs;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Entities;
using WalletApp.Domain.Events;
using WalletApp.Domain.Interfaces;

namespace WalletApp.Application.Services;

public class RemittanceService : IRemittanceService
{
    private readonly IWalletRepository _walletRepository;
    private readonly ITransactionRepository _transactionRepository;
    private readonly IOtpService _otpService;
    private readonly IMonCashClient _monCashClient;
    private readonly IConfiguration _config;
    private readonly IAmlService _amlService;
    private readonly IAuditLogRepository _auditLogRepository;
    private readonly IUnitOfWork _unitOfWork;

    public RemittanceService(
        IWalletRepository walletRepository,
        ITransactionRepository transactionRepository,
        IOtpService otpService,
        IMonCashClient monCashClient,
        IConfiguration config,
        IAmlService amlService,
        IAuditLogRepository auditLogRepository,
        IUnitOfWork unitOfWork)
    {
        _walletRepository = walletRepository;
        _transactionRepository = transactionRepository;
        _otpService = otpService;
        _monCashClient = monCashClient;
        _config = config;
        _amlService = amlService;
        _auditLogRepository = auditLogRepository;
        _unitOfWork = unitOfWork;
    }

    public Task<RemittanceRateResponse> GetExchangeRateAsync()
    {
        // Dynamic exchange rate: configurable per environment via appsettings / secret manager / provider
        var htgRate = _config.GetValue<decimal?>("Remittance:HtgRate") ?? 132.45m;
        var feePercentage = _config.GetValue<decimal?>("Remittance:FeePercentage") ?? 1.50m;
        var fixedFeeUsd = _config.GetValue<decimal?>("Remittance:FixedFeeUsd") ?? 1.00m;

        return Task.FromResult(new RemittanceRateResponse(
            UsdToHtgRate: htgRate,
            FeePercentage: feePercentage,
            FixedFeeUsd: fixedFeeUsd));
    }

    public async Task<RemittanceResponse> SendRemittanceAsync(Guid userId, RemittanceRequest request)
    {
        var legacyRequest = new SendRemittanceRequest(
            request.SourceWalletId, request.DestinationPhone, request.UsdcAmount, request.OtpCode);

        var result = await SendRemittanceToHaitiAsync(userId, legacyRequest);

        return new RemittanceResponse(
            result.Success, result.RemittanceReference, result.HtgAmount,
            result.ExchangeRate, result.RedirectUrl, result.ErrorMessage);
    }

    public async Task<PagedResult<RemittanceHistoryItem>> GetHistoryAsync(Guid userId, int page, int pageSize)
    {
        (page, pageSize) = PagedResult<RemittanceHistoryItem>.Normalize(page, pageSize);

        var txs = (await _transactionRepository.FindAsync(
            t => t.FromWallet != null && t.FromWallet.UserId == userId
                 && t.MonCashReference != null)).ToList();

        var total = txs.Count;
        var items = txs
            .OrderByDescending(t => t.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(t => new RemittanceHistoryItem(
                t.MonCashReference ?? string.Empty,
                t.MonCashStatus ?? "PENDING",
                t.Amount - (t.Fee ?? 0),
                t.HtgAmount ?? 0,
                t.ToAddress,
                t.CreatedAt,
                t.ConfirmedAt))
            .ToList();

        return new PagedResult<RemittanceHistoryItem>(items, page, pageSize, total);
    }

    public async Task<SendRemittanceResponse> SendRemittanceToHaitiAsync(Guid userId, SendRemittanceRequest request)
    {
        if (request.UsdcAmount <= 0m || request.UsdcAmount > 50_000m)
            return new SendRemittanceResponse(false, null, 0, 0, null, "Remittance amount must be between 0.01 and 50,000 USDC.");

        if (string.IsNullOrWhiteSpace(request.DestinationPhone))
            return new SendRemittanceResponse(false, null, 0, 0, null, "Destination phone is required.");

        // 1. Validate AML limits and 24h velocity checks
        var amlResult = await _amlService.ValidateTransactionAsync(userId, request.UsdcAmount);
        if (amlResult.IsFailure)
        {
            return new SendRemittanceResponse(false, null, 0, 0, null, amlResult.Error.Description);
        }

        bool isOtpValid = await _otpService.VerifyOtpAsync(userId, Domain.Enums.OtpPurpose.TransactionConfirm, request.OtpCode);
        if (!isOtpValid)
            return new SendRemittanceResponse(false, null, 0, 0, null, "Invalid or expired transaction OTP.");

        var wallet = await _walletRepository.GetByIdAsync(request.SourceWalletId);
        if (wallet is null || wallet.UserId != userId)
            return new SendRemittanceResponse(false, null, 0, 0, null, "Source wallet not found.");

        var rateResponse = await GetExchangeRateAsync();
        decimal fees = (request.UsdcAmount * (rateResponse.FeePercentage / 100)) + rateResponse.FixedFeeUsd;
        decimal totalDeductedUsdc = request.UsdcAmount + fees;
        decimal htgAmount = request.UsdcAmount * rateResponse.UsdToHtgRate;

        string orderId = "REMIT_" + Guid.NewGuid().ToString("N")[..12].ToUpper();
        var monCashResult = await _monCashClient.CreatePaymentAsync(orderId, htgAmount);

        if (!monCashResult.Success || string.IsNullOrEmpty(monCashResult.Token))
            return new SendRemittanceResponse(false, null, 0, 0, null,
                monCashResult.ErrorMessage ?? "Failed to initialize MonCash payment gateway.");

        var metadataJson = System.Text.Json.JsonSerializer.Serialize(new
        {
            destination_phone = request.DestinationPhone,
            order_id = orderId,
            fees_usdc = fees
        });

        var dbTx = new Transaction
        {
            FromWalletId = wallet.Id,
            ToAddress = request.DestinationPhone,
            Amount = totalDeductedUsdc,
            Fee = fees,
            BlockchainTxHash = null,
            Status = Domain.Enums.TransactionStatus.Pending,
            BlockchainNetwork = "MONCASH",
            OtpVerifiedAt = DateTime.UtcNow,
            MonCashReference = monCashResult.Token,
            MonCashStatus = "PENDING",
            HtgAmount = htgAmount,
            ExchangeRate = rateResponse.UsdToHtgRate,
            Metadata = metadataJson
        };

        await _transactionRepository.AddAsync(dbTx);

        // 2. Audit log entry for remittance initialization
        await _auditLogRepository.AddAsync(new AuditLog
        {
            UserId = userId,
            Action = "REMITTANCE_SENT",
            ResourceType = "Remittance",
            ResourceId = monCashResult.Token,
            Metadata = $"Remittance of ${request.UsdcAmount:F2} USDC ({htgAmount:F2} HTG) sent to {request.DestinationPhone}.",
            Severity = "INFO",
            CreatedAt = DateTime.UtcNow
        });

        await _unitOfWork.SaveChangesAsync();

        return new SendRemittanceResponse(
            Success: true,
            RemittanceReference: monCashResult.Token,
            HtgAmount: htgAmount,
            ExchangeRate: rateResponse.UsdToHtgRate,
            RedirectUrl: monCashResult.RedirectUrl,
            ErrorMessage: null);
    }

    public async Task<RemittanceStatusResponse?> GetRemittanceStatusAsync(string reference)
    {
        var txs = await _transactionRepository.FindAsync(t => t.MonCashReference == reference);
        var tx = txs.FirstOrDefault();
        if (tx is null) return null;

        return new RemittanceStatusResponse(
            Reference: tx.MonCashReference ?? "",
            Status: tx.MonCashStatus ?? "PENDING",
            UsdcAmount: tx.Amount - (tx.Fee ?? 0),
            HtgAmount: tx.HtgAmount ?? 0,
            DestinationPhone: tx.ToAddress,
            CreatedAt: tx.CreatedAt,
            ConfirmedAt: tx.ConfirmedAt);
    }

    public async Task<bool> ProcessMonCashWebhookAsync(string orderId, string transactionId, string status)
    {
        if (string.IsNullOrWhiteSpace(orderId))
            return false;

        var txs = await _transactionRepository.FindAsync(
            t => t.Metadata != null && t.Metadata.Contains(orderId));
        var tx = txs.FirstOrDefault(t => MatchesExactOrderId(t.Metadata, orderId));
        if (tx is null) return false;

        // Already in a final state — a redelivered webhook must be a no-op so it never
        // flips a SUCCESSFUL transaction back to FAILED (or re-settles it) on retry.
        if (tx.MonCashStatus is "SUCCESSFUL" or "FAILED")
            return true;

        bool isSuccess = status.Equals("SUCCESS", StringComparison.OrdinalIgnoreCase) ||
            status.Equals("successful", StringComparison.OrdinalIgnoreCase);

        if (isSuccess)
        {
            tx.MonCashStatus = "SUCCESSFUL";
            tx.Status = Domain.Enums.TransactionStatus.Confirmed;
            tx.ConfirmedAt = DateTime.UtcNow;
            tx.Confirmations = 1;
            tx.RaiseDomainEvent(TransactionCompletedDomainEvent.Create(
                tx.Id,
                tx.FromWallet?.UserId ?? Guid.Empty,
                tx.Amount,
                tx.BlockchainNetwork ?? "MONCASH",
                transactionId));
        }
        else
        {
            tx.MonCashStatus = "FAILED";
            tx.Status = Domain.Enums.TransactionStatus.Failed;
        }

        _transactionRepository.Update(tx);
        await _unitOfWork.SaveChangesAsync();
        return true;
    }

    private static bool MatchesExactOrderId(string? metadataJson, string expectedOrderId)
    {
        if (string.IsNullOrWhiteSpace(metadataJson) || string.IsNullOrWhiteSpace(expectedOrderId))
            return false;

        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(metadataJson);
            if (doc.RootElement.TryGetProperty("order_id", out var prop) && prop.ValueKind == System.Text.Json.JsonValueKind.String)
            {
                return string.Equals(prop.GetString(), expectedOrderId, StringComparison.Ordinal);
            }
        }
        catch (System.Text.Json.JsonException)
        {
            // Ignore malformed metadata
        }

        return false;
    }
}
