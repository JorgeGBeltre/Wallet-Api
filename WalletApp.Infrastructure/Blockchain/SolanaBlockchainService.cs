using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Solnet.Rpc;
using Solnet.Rpc.Builders;
using Solnet.Wallet;
using WalletApp.Application.Interfaces;

namespace WalletApp.Infrastructure.Blockchain
{
    public class SolanaBlockchainService : ISolanaBlockchainService
    {
        private readonly IRpcClient _rpcClient;
        private readonly string? _rpcUrl;
        private readonly string? _usdcMint;

        public SolanaBlockchainService(IOptions<BlockchainOptions> options)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            var solanaOpts = options.Value.Solana;
            _rpcUrl = solanaOpts.RpcUrl;
            _usdcMint = solanaOpts.UsdcMint;

            if (!string.IsNullOrWhiteSpace(solanaOpts.RpcUrl))
            {
                _rpcClient = ClientFactory.GetClient(solanaOpts.RpcUrl);
            }
            else
            {
                var cluster = solanaOpts.Network.Equals("Mainnet", StringComparison.OrdinalIgnoreCase)
                    ? Cluster.MainNet
                    : (solanaOpts.Network.Equals("Testnet", StringComparison.OrdinalIgnoreCase)
                        ? Cluster.TestNet
                        : Cluster.DevNet);
                _rpcClient = ClientFactory.GetClient(cluster);
            }
        }

        public async Task<decimal> GetBalanceAsync(string publicKey)
        {
            var result = await _rpcClient.GetBalanceAsync(publicKey);
            if (result.WasSuccessful)
            {
                return (decimal)result.Result.Value / 1_000_000_000m; // lamports to SOL
            }
            return 0m;
        }

        public async Task<string> SendTransactionAsync(byte[] senderPrivateKey, string destinationAddress, decimal amountSol)
        {
            // 1. Reconstruct Keypair
            var wallet = new Wallet(senderPrivateKey);
            var account = wallet.Account;

            // 2. Get recent blockhash
            var blockHashResult = await _rpcClient.GetLatestBlockHashAsync();
            if (!blockHashResult.WasSuccessful)
            {
                throw new Exception("Failed to fetch recent blockhash from Solana network.");
            }

            // 3. Build Transaction
            ulong lamports = (ulong)(amountSol * 1_000_000_000m);
            var tx = new TransactionBuilder()
                .SetRecentBlockHash(blockHashResult.Result.Value.Blockhash)
                .SetFeePayer(account)
                .AddInstruction(Solnet.Programs.SystemProgram.Transfer(account, new PublicKey(destinationAddress), lamports))
                .Build(account);

            // 4. Broadcast
            var txResult = await _rpcClient.SendTransactionAsync(tx);
            if (!txResult.WasSuccessful)
            {
                throw new Exception($"Solana transaction failed: {txResult.Reason}");
            }

            return txResult.Result; // This is the transaction hash (signature)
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
                var result = await _rpcClient.GetSignatureStatusesAsync(new System.Collections.Generic.List<string> { txHash }, searchTransactionHistory: true);
                if (result.WasSuccessful && result.Result?.Value != null && result.Result.Value.Count > 0)
                {
                    var status = result.Result.Value[0];
                    if (status != null)
                    {
                        if (status.Error != null)
                        {
                            return (0, false, true); // Transaction failed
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
                // In case of transient RPC connection failures, keep checking later
            }

            return (0, false, false);
        }

        public async Task<decimal> GetTokenBalanceAsync(string ownerAddress, string mint)
        {
            if (string.IsNullOrWhiteSpace(ownerAddress) || string.IsNullOrWhiteSpace(mint))
            {
                return 0m;
            }

            if (string.IsNullOrWhiteSpace(_rpcUrl))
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
                // In case of transient RPC connection failures or parsing errors, degrade to zero.
            }

            return 0m;
        }

        public async Task<decimal> GetUsdcBalanceAsync(string ownerAddress)
        {
            var mint = _usdcMint;
            if (string.IsNullOrWhiteSpace(mint))
            {
                return 0m;
            }

            return await GetTokenBalanceAsync(ownerAddress, mint);
        }

        /// <summary>
        /// Sums a set of already-scaled SPL token UI amounts (i.e. amounts divided by the mint's decimals,
        /// as returned by the RPC node). Pure and independently testable without a live RPC connection.
        /// </summary>
        public static decimal SumUiAmounts(IEnumerable<decimal> amounts)
        {
            if (amounts == null) return 0m;
            return amounts.Sum();
        }

        /// <summary>
        /// Converts a lamport amount into SOL. Pure and independently testable.
        /// </summary>
        public static decimal LamportsToSol(long lamports)
        {
            return (decimal)lamports / 1_000_000_000m;
        }

        /// <summary>
        /// Estimates the network fee (in SOL) for a standard single-signature transfer. The base
        /// network fee is a fixed 5000 lamports per signature, which is accurate for a standard
        /// transfer, so no RPC call is required. Degrades to the same constant previously
        /// hardcoded in WalletService on any error.
        /// </summary>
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
