using System.Threading.Tasks;

namespace WalletApp.Application.Interfaces
{
    public interface IBitcoinBlockchainService
    {
        Task<decimal> GetBalanceAsync(string publicKey);
        Task<string> SendTransactionAsync(byte[] senderPrivateKey, string destinationAddress, decimal amount);
        Task<(int Confirmations, bool IsConfirmed, bool IsFailed)> GetTransactionConfirmationsAsync(string txHash);
    }
}
