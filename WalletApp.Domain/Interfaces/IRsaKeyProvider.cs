using System.Security.Cryptography;

namespace WalletApp.Domain.Interfaces
{
    /// <summary>
    /// Provides the RSA key used to sign and validate JWT access tokens (RS256).
    /// A single instance is shared between the token signer and the JWT bearer
    /// validation pipeline so issued tokens can actually be verified.
    /// </summary>
    public interface IRsaKeyProvider
    {
        /// <summary>The RSA key pair (private key present when signing is required).</summary>
        RSA GetRsa();

        /// <summary>The current signing key identifier, surfaced as the JWT 'kid' header.</summary>
        string KeyId { get; }
    }
}
