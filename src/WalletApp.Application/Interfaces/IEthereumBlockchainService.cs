using System.Threading.Tasks;

namespace WalletApp.Application.Interfaces
{
    public interface IEthereumBlockchainService
    {
        Task<decimal> GetBalanceAsync(string publicKey);
        Task<string> SendTransactionAsync(byte[] senderPrivateKey, string destinationAddress, decimal amount);
        Task<(int Confirmations, bool IsConfirmed, bool IsFailed)> GetTransactionConfirmationsAsync(string txHash);
        Task<decimal> GetTokenBalanceAsync(string ownerAddress, string tokenContract, int decimals);
    }
}
