using System.Threading;
using System.Threading.Tasks;

namespace WalletApp.Application.Interfaces
{
    /// <summary>
    /// Validates a Google OAuth ID token (from GoogleJsonWebSignature) including audience
    /// validation against the configured client id. Abstracted so handlers can be unit
    /// tested without making a real network call.
    /// </summary>
    public interface IGoogleTokenValidator
    {
        /// <summary>Returns the validated payload, or null if the token is invalid / wrong audience.</summary>
        Task<GoogleTokenPayload?> ValidateAsync(string idToken, CancellationToken ct = default);
    }

    public sealed record GoogleTokenPayload(string Subject, string Email, string? Name);
}
