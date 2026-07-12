using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Memory;
using WalletApp.Application.Interfaces;

namespace WalletApp.Infrastructure.Redis
{
    /// <summary>
    /// In-memory <see cref="ITokenBlacklist"/> used when Redis is not configured (development).
    /// Entries expire via the memory cache TTL. Note: state is per-instance, so it does not span
    /// multiple API replicas — Redis is required for that.
    /// </summary>
    public sealed class InMemoryTokenBlacklist : ITokenBlacklist
    {
        private const string KeyPrefix = "jwt:revoked:";

        private readonly IMemoryCache _cache;

        public InMemoryTokenBlacklist(IMemoryCache cache) => _cache = cache;

        public Task BlacklistAsync(string jti, TimeSpan ttl, CancellationToken ct = default)
        {
            if (!string.IsNullOrWhiteSpace(jti) && ttl > TimeSpan.Zero)
                _cache.Set(KeyPrefix + jti, true, ttl);

            return Task.CompletedTask;
        }

        public Task<bool> IsBlacklistedAsync(string jti, CancellationToken ct = default)
        {
            var listed = !string.IsNullOrWhiteSpace(jti) && _cache.TryGetValue(KeyPrefix + jti, out _);
            return Task.FromResult(listed);
        }
    }
}
