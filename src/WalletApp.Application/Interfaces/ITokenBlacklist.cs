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
    }
}
