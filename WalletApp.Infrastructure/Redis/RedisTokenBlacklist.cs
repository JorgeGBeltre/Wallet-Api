using System;
using System.Threading;
using System.Threading.Tasks;
using StackExchange.Redis;
using WalletApp.Application.Interfaces;

namespace WalletApp.Infrastructure.Redis
{
    /// <summary>
    /// Redis-backed <see cref="ITokenBlacklist"/>. Each revoked jti is a key with a TTL equal to
    /// the token's remaining lifetime, so entries expire on their own and the set stays small.
    /// </summary>
    public sealed class RedisTokenBlacklist : ITokenBlacklist
    {
        private const string KeyPrefix = "jwt:revoked:";

        private readonly IConnectionMultiplexer _multiplexer;

        public RedisTokenBlacklist(IConnectionMultiplexer multiplexer) => _multiplexer = multiplexer;

        public Task BlacklistAsync(string jti, TimeSpan ttl, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(jti) || ttl <= TimeSpan.Zero)
                return Task.CompletedTask;

            return _multiplexer.GetDatabase().StringSetAsync(KeyPrefix + jti, "1", ttl);
        }

        public async Task<bool> IsBlacklistedAsync(string jti, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(jti))
                return false;

            return await _multiplexer.GetDatabase().KeyExistsAsync(KeyPrefix + jti);
        }
    }
}
