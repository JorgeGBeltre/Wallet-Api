using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using WalletApp.Application.Interfaces;
using WalletApp.Domain.Interfaces;
using WalletApp.Shared;

namespace WalletApp.Application.Services;

public class AmlService : IAmlService
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, System.Threading.SemaphoreSlim> s_userGates = new();
    private readonly IUserRepository _userRepository;
    private readonly IWalletRepository _walletRepository;
    private readonly ITransactionRepository _transactionRepository;
    private readonly IPriceOracle _priceOracle;

    public AmlService(
        IUserRepository userRepository,
        IWalletRepository walletRepository,
        ITransactionRepository transactionRepository,
        IPriceOracle priceOracle)
    {
        _userRepository = userRepository;
        _walletRepository = walletRepository;
        _transactionRepository = transactionRepository;
        _priceOracle = priceOracle;
    }

    public async Task<Result> ValidateTransactionAsync(Guid userId, decimal amount, string? blockchainNetwork = null)
    {
        var gate = s_userGates.GetOrAdd(userId, _ => new System.Threading.SemaphoreSlim(1, 1));
        await gate.WaitAsync();
        try
        {
            var user = await _userRepository.GetByIdAsync(userId);
            if (user is null)
            {
                return Result.Failure(new Error("User.NotFound", "User not found."));
            }

            bool isKycVerified = string.Equals(user.KycStatus, "APPROVED", StringComparison.OrdinalIgnoreCase)
                                 || string.Equals(user.KycStatus, "VERIFIED", StringComparison.OrdinalIgnoreCase);

            decimal maxSingleTx = isKycVerified ? 2500m : 200m;
            decimal maxDailyTx = isKycVerified ? 10000m : 500m;

            var prices = await _priceOracle.GetUsdPricesAsync();
            string currentSymbol = GetSymbolFromNetwork(blockchainNetwork);
            decimal spotPrice = prices.TryGetValue(currentSymbol, out var p) && p > 0m
                ? p
                : GetConservativeFallbackUsdPrice(currentSymbol);
            decimal amountUsd = amount * spotPrice;

            if (amountUsd > maxSingleTx)
            {
                return Result.Failure(new Error(
                    "Aml.TransactionLimitExceeded",
                    $"Transaction amount (${amountUsd:F2} USD) exceeds the single transaction limit of ${maxSingleTx:F2} USD for your verification level."));
            }

            var wallets = await _walletRepository.GetByUserIdAsync(userId);
            var walletIds = wallets.Select(w => w.Id).ToList();

            var cutoff = DateTime.UtcNow.AddDays(-1);
            var recentTxs = await _transactionRepository.FindAsync(
                t => t.FromWalletId.HasValue
                     && walletIds.Contains(t.FromWalletId.Value)
                     && t.CreatedAt >= cutoff
                     && t.Status != Domain.Enums.TransactionStatus.Failed);

            decimal dailySpentUsd = 0m;
            foreach (var tx in recentTxs)
            {
                string txSymbol = GetSymbolFromNetwork(tx.BlockchainNetwork);
                decimal txSpotPrice = prices.TryGetValue(txSymbol, out var priceVal) && priceVal > 0m
                    ? priceVal
                    : GetConservativeFallbackUsdPrice(txSymbol);
                dailySpentUsd += tx.Amount * txSpotPrice;
            }

            if (dailySpentUsd + amountUsd > maxDailyTx)
            {
                return Result.Failure(new Error(
                    "Aml.DailyLimitExceeded",
                    $"Transaction of ${amountUsd:F2} USD exceeds your 24-hour transfer limit of ${maxDailyTx:F2} USD (Already spent in 24h: ${dailySpentUsd:F2} USD)."));
            }

            return Result.Success();
        }
        finally
        {
            gate.Release();
        }
    }

    private static decimal GetConservativeFallbackUsdPrice(string symbol) => symbol switch
    {
        "BTC" => 95000m,
        "ETH" => 3200m,
        "SOL" => 160m,
        _ => 1.0m
    };

    private static string GetSymbolFromNetwork(string? network)
    {
        if (string.IsNullOrWhiteSpace(network)) return "USDC";
        var upper = network.ToUpperInvariant();
        if (upper.Contains("USDC")) return "USDC";
        if (upper.Contains("BTC")) return "BTC";
        if (upper.Contains("ETH") || upper.Contains("SEPOLIA")) return "ETH";
        if (upper.Contains("SOL")) return "SOL";
        return "USDC";
    }
}
