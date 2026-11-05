using System.Threading.Tasks;

namespace WalletApp.Application.Interfaces
{
    public interface IEthereumBlockchainService
    {
        Task<decimal> GetBalanceAsync(string publicKey);
        Task<string> SendTransactionAsync(byte[] senderPrivateKey, string destinationAddress, decimal amount);
        Task<string> SendUsdcAsync(byte[] senderPrivateKey, string destinationAddress, decimal amount);
        Task<(int Confirmations, bool IsConfirmed, bool IsFailed)> GetTransactionConfirmationsAsync(string txHash);
        Task<decimal> GetTokenBalanceAsync(string ownerAddress, string tokenContract, int decimals);

        /// <summary>
        /// Gets the USDC ERC-20 balance for the given owner address, resolving the configured
        /// USDC contract/decimals internally so callers don't need Infrastructure config types.
        /// Returns 0 if USDC is not configured for this chain or on any error.
        /// </summary>
        Task<decimal> GetUsdcBalanceAsync(string ownerAddress);

        /// <summary>
        /// Estimates the network fee (in ETH) for a standard transfer based on the current gas
        /// price. Degrades to a safe constant fallback if the RPC is unconfigured or unreachable.
        /// </summary>
        Task<decimal> EstimateFeeAsync();

        /// <summary>
        /// Lightweight liveness probe of the configured Ethereum RPC (a block-number call).
        /// Returns false when the RPC is unconfigured (empty or the sample placeholder) or
        /// unreachable, without throwing.
        /// </summary>
        Task<bool> IsHealthyAsync();
    }
}
