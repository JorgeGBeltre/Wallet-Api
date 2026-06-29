using System;
using System.Threading;
using System.Threading.Tasks;
using StackExchange.Redis;
using WalletApp.Application.Interfaces;

namespace WalletApp.Infrastructure.Redis
{
    /// <summary>
    /// Redis-backed <see cref="IRetRegistry"/>. RETs live for <see cref="Ttl"/> — long
    /// enough to cover the current 30s rotation window plus drift — and are removed
    /// atomically on resolve so a single token can fund at most one transfer.
    /// </summary>
    public sealed class RedisRetRegistry : IRetRegistry
    {
        private const string KeyPrefix = "ret:";
        private static readonly TimeSpan Ttl = TimeSpan.FromSeconds(60);

        private readonly IConnectionMultiplexer _multiplexer;

        public RedisRetRegistry(IConnectionMultiplexer multiplexer) => _multiplexer = multiplexer;

        public Task RegisterAsync(string ret, Guid userId, CancellationToken ct = default)
            => _multiplexer.GetDatabase().StringSetAsync(KeyPrefix + ret, userId.ToString(), Ttl);

        public async Task<Guid?> ResolveAndConsumeAsync(string ret, CancellationToken ct = default)
        {
            // GETDEL: atomic read-and-delete, so the token cannot be replayed.
            var value = await _multiplexer.GetDatabase().StringGetDeleteAsync(KeyPrefix + ret);
            if (value.IsNullOrEmpty)
                return null;

            return Guid.TryParse(value.ToString(), out var userId) ? userId : null;
        }
    }
}
