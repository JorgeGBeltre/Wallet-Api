using System;
using System.Threading;
using System.Threading.Tasks;

namespace WalletApp.Application.Interfaces
{
    /// <summary>
    /// Short-lived store mapping a rotating Entry Token (RET) to the user that
    /// registered it. The receiver publishes its current RET on every 30s
    /// rotation; the sender resolves the scanned RET back to that user.
    /// Entries expire automatically and are single-use (consumed on resolve).
    /// </summary>
    public interface IRetRegistry
    {
        /// <summary>Registers the caller's current RET if unowned or already owned by the same user.</summary>
        Task RegisterAsync(string ret, Guid userId, CancellationToken ct = default);

        /// <summary>Atomically registers <paramref name="ret"/> for <paramref name="userId"/> only if unowned or already owned by <paramref name="userId"/>.</summary>
        Task<bool> TryRegisterAsync(string ret, Guid userId, CancellationToken ct = default);

        /// <summary>Reads the owner of <paramref name="ret"/> without consuming it (returns null if missing/expired).</summary>
        Task<Guid?> PeekAsync(string ret, CancellationToken ct = default);

        /// <summary>
        /// Returns the user that registered <paramref name="ret"/> and atomically removes it
        /// (single-use, anti-replay). Returns null when the RET is unknown or expired.
        /// </summary>
        Task<Guid?> ResolveAndConsumeAsync(string ret, CancellationToken ct = default);
    }
}
