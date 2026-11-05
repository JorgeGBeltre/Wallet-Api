using System.Threading.Tasks;

namespace WalletApp.Application.Interfaces
{
    public interface ISolanaBlockchainService
    {
        Task<decimal> GetBalanceAsync(string publicKey);
        Task<string> SendTransactionAsync(byte[] senderPrivateKey, string destinationAddress, decimal amountSol);
        Task<string> SendUsdcAsync(byte[] senderPrivateKey, string destinationAddress, decimal amount);
        Task<(int Confirmations, bool IsConfirmed, bool IsFailed)> GetTransactionConfirmationsAsync(string txHash);

        /// <summary>
        /// Gets the SPL token balance (UI amount, already scaled by the mint's decimals) for the given
        /// owner address and mint. Returns 0 if the owner holds no accounts for the mint or on any error.
        /// </summary>
        Task<decimal> GetTokenBalanceAsync(string ownerAddress, string mint);

        /// <summary>
        /// Gets the USDC SPL token balance for the given owner address, resolving the configured
        /// USDC mint internally so callers don't need Infrastructure config types. Returns 0 if
        /// USDC is not configured for this chain or on any error.
        /// </summary>
        Task<decimal> GetUsdcBalanceAsync(string ownerAddress);

        /// <summary>Probes the configured Solana RPC node for readiness/health checks.</summary>
        Task<bool> IsHealthyAsync();

        /// <summary>
        /// Estimates the network fee (in SOL) for a standard single-signature transfer.
        /// Degrades to a safe constant fallback on any error.
        /// </summary>
        Task<decimal> EstimateFeeAsync();
    }
}
