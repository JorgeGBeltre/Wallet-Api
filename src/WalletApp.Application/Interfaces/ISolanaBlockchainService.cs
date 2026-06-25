using System.Threading.Tasks;

namespace WalletApp.Application.Interfaces
{
    public interface ISolanaBlockchainService
    {
        Task<decimal> GetBalanceAsync(string publicKey);
        Task<string> SendTransactionAsync(byte[] senderPrivateKey, string destinationAddress, decimal amountSol);
        Task<(int Confirmations, bool IsConfirmed, bool IsFailed)> GetTransactionConfirmationsAsync(string txHash);

        /// <summary>Probes the configured Solana RPC node for readiness/health checks.</summary>
        Task<bool> IsHealthyAsync();
    }
}
