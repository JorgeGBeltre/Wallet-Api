using System.Threading.Tasks;

namespace WalletApp.Application.Interfaces
{
    public interface IBitcoinBlockchainService
    {
        Task<decimal> GetBalanceAsync(string publicKey);
        Task<string> SendTransactionAsync(byte[] senderPrivateKey, string destinationAddress, decimal amount);
        Task<(int Confirmations, bool IsConfirmed, bool IsFailed)> GetTransactionConfirmationsAsync(string txHash);

        /// <summary>
        /// Estimates the network fee (in BTC) for a standard segwit transfer based on the current
        /// fee-rate estimate. Degrades to a safe constant fallback if the RPC is unconfigured or
        /// unreachable.
        /// </summary>
        Task<decimal> EstimateFeeAsync();
    }
}
