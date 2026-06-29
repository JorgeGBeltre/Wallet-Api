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

        public Task RegisterAsync(string ret, Guid userId, CancellationToken ct = default)
        {
            _entries[ret] = (userId, DateTime.UtcNow.Add(Ttl));
            return Task.CompletedTask;
        }

        public Task<Guid?> ResolveAndConsumeAsync(string ret, CancellationToken ct = default)
        {
            if (_entries.TryRemove(ret, out var entry) && entry.ExpiresAt > DateTime.UtcNow)
                return Task.FromResult<Guid?>(entry.UserId);

            return Task.FromResult<Guid?>(null);
        }
    }
}
