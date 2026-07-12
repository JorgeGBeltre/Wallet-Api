namespace WalletApp.Domain.Interfaces
{
    public interface IArgon2Service
    {
        string HashPassword(string password, byte[] salt);
        bool VerifyPassword(string password, string hash, byte[] salt);
        byte[] GenerateSalt();
    }
}
