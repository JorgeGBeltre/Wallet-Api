using System;
using System.Text;
using System.Threading.Tasks;
using WalletApp.Domain.Interfaces;

namespace WalletApp.Application.Auth.Commands.TwoFactor;

internal static class TotpSecretProtector
{
    private const string Prefix = "enc:";

    public static async Task<string> ProtectAsync(string plainBase32Secret, IKeyVaultService? keyVaultService)
    {
        if (string.IsNullOrEmpty(plainBase32Secret) || keyVaultService is null)
            return plainBase32Secret;

        var bytes = Encoding.UTF8.GetBytes(plainBase32Secret);
        try
        {
            var cipher = await keyVaultService.EncryptPrivateKeyAsync(bytes);
            return Prefix + cipher;
        }
        finally
        {
            Array.Clear(bytes, 0, bytes.Length);
        }
    }

    public static async Task<string> UnprotectAsync(string storedSecret, IKeyVaultService? keyVaultService)
    {
        if (string.IsNullOrEmpty(storedSecret) ||
            !storedSecret.StartsWith(Prefix, StringComparison.Ordinal) ||
            keyVaultService is null)
        {
            return storedSecret;
        }

        var bytes = await keyVaultService.DecryptPrivateKeyAsync(storedSecret[Prefix.Length..]);
        try
        {
            return Encoding.UTF8.GetString(bytes);
        }
        finally
        {
            Array.Clear(bytes, 0, bytes.Length);
        }
    }
}
