using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Enums;
using WalletApp.Domain.Interfaces;

namespace WalletApp.Infrastructure.Blockchain
{
    /// <summary>
    /// Background service that periodically polls for pending/broadcasting transactions,
    /// queries the respective blockchain networks (both Mainnet and Testnet/Devnet) to update
    /// confirmation counts, and marks transactions as Confirmed or Failed based on live on-chain results.
    /// </summary>
    public sealed class TransactionConfirmationProcessor : BackgroundService
    {
        private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(15);
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<TransactionConfirmationProcessor> _logger;

        public TransactionConfirmationProcessor(
            IServiceScopeFactory scopeFactory,
            ILogger<TransactionConfirmationProcessor> logger)
        {
            _scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("Transaction Confirmation background service is starting.");

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await ProcessPendingTransactionsAsync(stoppingToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error occurred while verifying transaction confirmations.");
                }

                try
                {
                    await Task.Delay(PollInterval, stoppingToken);
                }
                catch (TaskCanceledException)
                {
                    break;
                }
            }

            _logger.LogInformation("Transaction Confirmation background service is stopping.");
        }

        private async Task ProcessPendingTransactionsAsync(CancellationToken ct)
        {
            using var scope = _scopeFactory.CreateScope();
            var transactionRepo = scope.ServiceProvider.GetRequiredService<ITransactionRepository>();
            var solanaService = scope.ServiceProvider.GetRequiredService<ISolanaBlockchainService>();
            var ethereumService = scope.ServiceProvider.GetRequiredService<IEthereumBlockchainService>();
            var bitcoinService = scope.ServiceProvider.GetRequiredService<IBitcoinBlockchainService>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

            var pendingTxs = (await transactionRepo.GetPendingTransactionsAsync()).ToList();
            if (pendingTxs.Count == 0)
            {
                return;
            }

            _logger.LogInformation("Found {Count} pending transactions to verify on-chain confirmations.", pendingTxs.Count);
            bool anyChanges = false;

            foreach (var tx in pendingTxs)
            {
                if (!string.IsNullOrWhiteSpace(tx.MonCashReference) ||
                    string.Equals(tx.BlockchainNetwork, "MONCASH", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (string.IsNullOrWhiteSpace(tx.BlockchainTxHash))
                {
                    _logger.LogWarning("Transaction {TxId} has no tx hash; marking as Failed.", tx.Id);
                    tx.Status = TransactionStatus.Failed;
                    anyChanges = true;
                    continue;
                }

                var net = (tx.BlockchainNetwork ?? string.Empty).Trim().ToUpperInvariant();
                bool isBtc = net is "BTC" or "BTC_MAINNET" or "BTC_TESTNET";
                bool isEth = net is "ETH" or "ETH_MAINNET" or "ETH_SEPOLIA" or "USDC_ETH";
                bool isSol = net is "SOL" or "SOL_MAINNET" or "SOL_DEVNET" or "USDC_SOL";

                // Bitcoin blocks average 10 min (~30-60+ min for 3 confirmations); allow 3 hours for BTC, 30 min for EVM/Solana.
                var timeout = isBtc ? TimeSpan.FromHours(3) : TimeSpan.FromMinutes(30);

                try
                {
                    int confirmations = tx.Confirmations;
                    bool isConfirmed = false;
                    bool isFailed = false;

                    // Always check live on-chain confirmation status FIRST so transactions mined during worker
                    // downtime or network congestion are never falsely marked Failed before probing the node.
                    if (isSol)
                    {
                        (confirmations, isConfirmed, isFailed) = await solanaService.GetTransactionConfirmationsAsync(tx.BlockchainTxHash);
                    }
                    else if (isEth)
                    {
                        (confirmations, isConfirmed, isFailed) = await ethereumService.GetTransactionConfirmationsAsync(tx.BlockchainTxHash);
                    }
                    else if (isBtc)
                    {
                        (confirmations, isConfirmed, isFailed) = await bitcoinService.GetTransactionConfirmationsAsync(tx.BlockchainTxHash);
                    }
                    else
                    {
                        continue;
                    }

                    if (isFailed)
                    {
                        _logger.LogError("Transaction {TxId} with hash {Hash} failed on-chain.", tx.Id, tx.BlockchainTxHash);
                        tx.Status = TransactionStatus.Failed;
                        anyChanges = true;
                    }
                    else if (isConfirmed || confirmations >= tx.RequiredConfirmations)
                    {
                        _logger.LogInformation("Transaction {TxId} with hash {Hash} has reached on-chain confirmation ({Conf} confirmations).", tx.Id, tx.BlockchainTxHash, confirmations);
                        tx.Confirmations = Math.Max(confirmations, tx.RequiredConfirmations);
                        tx.Status = TransactionStatus.Confirmed;
                        tx.ConfirmedAt = DateTime.UtcNow;
                        anyChanges = true;
                    }
                    else if (confirmations > tx.Confirmations)
                    {
                        _logger.LogInformation("Transaction {TxId} confirmations updated on-chain from {Old} to {New}.", tx.Id, tx.Confirmations, confirmations);
                        tx.Confirmations = confirmations;
                        anyChanges = true;
                    }
                    else if (confirmations == 0 && DateTime.UtcNow - tx.CreatedAt > timeout)
                    {
                        _logger.LogWarning("Transaction {TxId} with hash {Hash} remained unconfirmed past {Minutes} minutes; marking as Failed.",
                            tx.Id, tx.BlockchainTxHash, timeout.TotalMinutes);
                        tx.Status = TransactionStatus.Failed;
                        anyChanges = true;
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Error while checking confirmations for transaction {TxId}.", tx.Id);
                }
            }

            if (anyChanges)
            {
                await unitOfWork.SaveChangesAsync(ct);
            }
        }
    }
}
