using System;
using System.Threading;
using System.Threading.Tasks;

namespace WalletApp.Application.Interfaces
{
    /// <summary>
    /// Revocation list for still-valid access tokens (keyed by their <c>jti</c>). Logout adds the
    /// current token's jti for the remainder of its lifetime; the JWT middleware rejects any
    /// request whose jti is listed, so a token stops working immediately instead of at expiry.
    /// </summary>
    public interface ITokenBlacklist
    {
        Task BlacklistAsync(string jti, TimeSpan ttl, CancellationToken ct = default);

        Task<bool> IsBlacklistedAsync(string jti, CancellationToken ct = default);

        /// <summary>
        /// Revokes all existing tokens for a given user up to the current timestamp.
        /// Useful when password is changed/reset or refresh token theft is detected.
        /// </summary>
        Task RevokeUserTokensAsync(Guid userId, TimeSpan ttl, CancellationToken ct = default);

        /// <summary>
        /// Checks if a user's tokens issued on or before <paramref name="issuedAtUnix"/> have been revoked.
        /// </summary>
        Task<bool> IsUserRevokedAsync(Guid userId, long issuedAtUnix, CancellationToken ct = default);
    }
}
