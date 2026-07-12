namespace WalletApp.Domain.Interfaces
{
    public interface IEncryptionService
    {
        string Encrypt(byte[] plainBytes, byte[] key);
        byte[] Decrypt(string cipherText, byte[] key);
    }
}
