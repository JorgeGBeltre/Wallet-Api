using System.Threading.Tasks;

namespace WalletApp.Domain.Interfaces
{
    public interface IKeyVaultService
    {
        Task<string> EncryptPrivateKeyAsync(byte[] privateKeyBytes);
        Task<byte[]> DecryptPrivateKeyAsync(string encryptedPrivateKey);
    }
}
