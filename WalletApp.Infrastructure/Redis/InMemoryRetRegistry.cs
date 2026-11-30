using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using WalletApp.Application.Interfaces;

namespace WalletApp.Infrastructure.Redis
{
    /// <summary>
    /// Process-local fallback used when no Redis connection string is configured.
    /// Behaves like <see cref="RedisRetRegistry"/> (TTL + single-use) but only within
    /// a single instance — fine for local development, not for a scaled-out deployment.
    /// </summary>
    public sealed class InMemoryRetRegistry : IRetRegistry
    {
        private static readonly TimeSpan Ttl = TimeSpan.FromSeconds(60);
        private readonly ConcurrentDictionary<string, (Guid UserId, DateTime ExpiresAt)> _entries = new();

        private readonly object _gate = new();

        public Task RegisterAsync(string ret, Guid userId, CancellationToken ct = default)
            => TryRegisterAsync(ret, userId, ct);

        public Task<bool> TryRegisterAsync(string ret, Guid userId, CancellationToken ct = default)
        {
            var normalized = ret.ToUpperInvariant();
            var now = DateTime.UtcNow;
            lock (_gate)
            {
                if (_entries.TryGetValue(normalized, out var existing) &&
                    existing.ExpiresAt > now &&
                    existing.UserId != userId)
                {
                    return Task.FromResult(false);
                }

                _entries[normalized] = (userId, now.Add(Ttl));
                return Task.FromResult(true);
            }
        }

        public Task<Guid?> PeekAsync(string ret, CancellationToken ct = default)
        {
            var normalized = ret.ToUpperInvariant();
            lock (_gate)
            {
                if (_entries.TryGetValue(normalized, out var entry) && entry.ExpiresAt > DateTime.UtcNow)
                    return Task.FromResult<Guid?>(entry.UserId);
                return Task.FromResult<Guid?>(null);
            }
        }

        public Task<Guid?> ResolveAndConsumeAsync(string ret, CancellationToken ct = default)
        {
            var normalized = ret.ToUpperInvariant();
            lock (_gate)
            {
                if (_entries.TryRemove(normalized, out var entry) && entry.ExpiresAt > DateTime.UtcNow)
                    return Task.FromResult<Guid?>(entry.UserId);

                return Task.FromResult<Guid?>(null);
            }
        }
    }
}
