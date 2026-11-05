using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Solnet.Programs;
using Solnet.Rpc;
using Solnet.Rpc.Builders;
using Solnet.Wallet;
using WalletApp.Application.Interfaces;

namespace WalletApp.Infrastructure.Blockchain
{
    public class SolanaBlockchainService : ISolanaBlockchainService
    {
        public const string MainnetUsdcMint = "EPjFWdd5AufqSSqeM2qN1xzybapC8G4wEGGkZwyTDt1v";

        private readonly IRpcClient _rpcClient;
        private readonly string? _rpcUrl;
        private readonly string? _usdcMint;
        private readonly int _usdcDecimals;
        private readonly bool _isMainnet;

        public SolanaBlockchainService(IOptions<BlockchainOptions> options)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            var solanaOpts = options.Value.Solana;
            _rpcUrl = solanaOpts.RpcUrl;
            _usdcMint = solanaOpts.UsdcMint;
            _usdcDecimals = solanaOpts.UsdcDecimals > 0 ? solanaOpts.UsdcDecimals : 6;
            _isMainnet = solanaOpts.IsMainnet;

            if (!string.IsNullOrWhiteSpace(solanaOpts.RpcUrl))
            {
                _rpcClient = ClientFactory.GetClient(solanaOpts.RpcUrl);
            }
            else
            {
                var cluster = solanaOpts.IsMainnet
                    ? Cluster.MainNet
                    : (solanaOpts.Network.Equals("Testnet", StringComparison.OrdinalIgnoreCase)
                        ? Cluster.TestNet
                        : Cluster.DevNet);
                _rpcClient = ClientFactory.GetClient(cluster);
            }
        }

        private string? ResolveUsdcMint()
        {
            if (!string.IsNullOrWhiteSpace(_usdcMint))
                return _usdcMint;

            return _isMainnet ? MainnetUsdcMint : null;
        }

        public async Task<decimal> GetBalanceAsync(string publicKey)
        {
            var result = await _rpcClient.GetBalanceAsync(publicKey);
            if (result.WasSuccessful)
            {
                return (decimal)result.Result.Value / 1_000_000_000m;
            }
            return 0m;
        }

        public async Task<string> SendTransactionAsync(byte[] senderPrivateKey, string destinationAddress, decimal amountSol)
        {
            var wallet = new Wallet(senderPrivateKey);
            var account = wallet.Account;

            var blockHashResult = await _rpcClient.GetLatestBlockHashAsync();
            if (!blockHashResult.WasSuccessful)
            {
                throw new Exception("Failed to fetch recent blockhash from Solana network.");
            }

            ulong lamports = (ulong)Math.Round(amountSol * 1_000_000_000m, 0, MidpointRounding.AwayFromZero);
            var tx = new TransactionBuilder()
                .SetRecentBlockHash(blockHashResult.Result.Value.Blockhash)
                .SetFeePayer(account)
                .AddInstruction(SystemProgram.Transfer(account, new PublicKey(destinationAddress), lamports))
                .Build(account);

            var txResult = await _rpcClient.SendTransactionAsync(tx);
            if (!txResult.WasSuccessful)
            {
                throw new Exception($"Solana transaction failed: {txResult.Reason}");
            }

            return txResult.Result;
        }

        public async Task<string> SendUsdcAsync(byte[] senderPrivateKey, string destinationAddress, decimal amount)
        {
            if (senderPrivateKey == null || senderPrivateKey.Length == 0)
                throw new ArgumentNullException(nameof(senderPrivateKey));
            if (string.IsNullOrWhiteSpace(destinationAddress))
                throw new ArgumentNullException(nameof(destinationAddress));
            if (amount <= 0)
                throw new ArgumentException("Amount must be greater than zero.", nameof(amount));

            var mintStr = ResolveUsdcMint();
            if (string.IsNullOrWhiteSpace(mintStr))
                throw new InvalidOperationException("Solana USDC mint (Blockchain:Solana:UsdcMint) is not configured.");

            var wallet = new Wallet(senderPrivateKey);
            var senderAccount = wallet.Account;
            var destinationOwner = new PublicKey(destinationAddress);
            var mintPubKey = new PublicKey(mintStr);

            var senderAta = AssociatedTokenAccountProgram.DeriveAssociatedTokenAccount(senderAccount.PublicKey, mintPubKey);
            var destAta = AssociatedTokenAccountProgram.DeriveAssociatedTokenAccount(destinationOwner, mintPubKey);

            ulong rawAmount = (ulong)Math.Round(amount * (decimal)Math.Pow(10, _usdcDecimals), 0, MidpointRounding.AwayFromZero);

            var blockHashResult = await _rpcClient.GetLatestBlockHashAsync();
            if (!blockHashResult.WasSuccessful)
                throw new Exception("Failed to fetch recent blockhash from Solana network.");

            var txBuilder = new TransactionBuilder()
                .SetRecentBlockHash(blockHashResult.Result.Value.Blockhash)
                .SetFeePayer(senderAccount);

            // Automatically create the recipient's Associated Token Account if it does not exist yet
            var destAccountInfo = await _rpcClient.GetAccountInfoAsync(destAta.Key);
            if (!destAccountInfo.WasSuccessful || destAccountInfo.Result?.Value == null)
            {
                txBuilder.AddInstruction(
                    AssociatedTokenAccountProgram.CreateAssociatedTokenAccount(
                        senderAccount,
                        destinationOwner,
                        mintPubKey));
            }

            txBuilder.AddInstruction(
                TokenProgram.TransferChecked(
                    senderAta,
                    destAta,
                    rawAmount,
                    _usdcDecimals,
                    senderAccount,
                    mintPubKey));

            var signedTx = txBuilder.Build(senderAccount);
            var txResult = await _rpcClient.SendTransactionAsync(signedTx);
            if (!txResult.WasSuccessful)
                throw new Exception($"Solana SPL USDC transaction failed: {txResult.Reason}");

            return txResult.Result;
        }

        public async Task<bool> IsHealthyAsync()
        {
            try
            {
                var result = await _rpcClient.GetHealthAsync();
                return result.WasSuccessful &&
                       string.Equals(result.Result, "ok", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        public async Task<(int Confirmations, bool IsConfirmed, bool IsFailed)> GetTransactionConfirmationsAsync(string txHash)
        {
            if (string.IsNullOrWhiteSpace(txHash))
                return (0, false, false);

            try
            {
                var result = await _rpcClient.GetSignatureStatusesAsync(new List<string> { txHash }, searchTransactionHistory: true);
                if (result.WasSuccessful && result.Result?.Value != null && result.Result.Value.Count > 0)
                {
                    var status = result.Result.Value[0];
                    if (status != null)
                    {
                        if (status.Error != null)
                        {
                            return (0, false, true);
                        }

                        int confirmations = (int)(status.Confirmations ?? 0);
                        bool isConfirmed = status.ConfirmationStatus == "finalized" ||
                                           status.ConfirmationStatus == "confirmed" ||
                                           confirmations >= 3;

                        return (confirmations, isConfirmed, false);
                    }
                }
            }
            catch
            {
                // Transient RPC failure; retry later
            }

            return (0, false, false);
        }

        public async Task<decimal> GetTokenBalanceAsync(string ownerAddress, string mint)
        {
            if (string.IsNullOrWhiteSpace(ownerAddress) || string.IsNullOrWhiteSpace(mint))
            {
                return 0m;
            }

            if (string.IsNullOrWhiteSpace(_rpcUrl) && !_isMainnet)
            {
                return 0m;
            }

            try
            {
                var result = await _rpcClient.GetTokenAccountsByOwnerAsync(ownerAddress, mint, null);
                if (result.WasSuccessful && result.Result?.Value != null)
                {
                    var amounts = result.Result.Value
                        .Select(a => a.Account?.Data?.Parsed?.Info?.TokenAmount?.AmountDecimal ?? 0m);
                    return SumUiAmounts(amounts);
                }
            }
            catch
            {
                // Degrade gracefully to zero
            }

            return 0m;
        }

        public async Task<decimal> GetUsdcBalanceAsync(string ownerAddress)
        {
            var mint = ResolveUsdcMint();
            if (string.IsNullOrWhiteSpace(mint))
            {
                return 0m;
            }

            return await GetTokenBalanceAsync(ownerAddress, mint);
        }

        public static decimal SumUiAmounts(IEnumerable<decimal> amounts)
        {
            if (amounts == null) return 0m;
            return amounts.Sum();
        }

        public static decimal LamportsToSol(long lamports)
        {
            return (decimal)lamports / 1_000_000_000m;
        }

        public Task<decimal> EstimateFeeAsync()
        {
            const long baseFeeLamports = 5000;
            try
            {
                return Task.FromResult(LamportsToSol(baseFeeLamports));
            }
            catch
            {
                return Task.FromResult(0.000005m);
            }
        }
    }
}
