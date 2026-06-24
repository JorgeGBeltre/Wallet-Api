using System.Threading.Tasks;

namespace WalletApp.Application.Interfaces
{
    public interface ISolanaBlockchainService
    {
        Task<decimal> GetBalanceAsync(string publicKey);
        Task<string> SendTransactionAsync(byte[] senderPrivateKey, string destinationAddress, decimal amountSol);
    }
}
