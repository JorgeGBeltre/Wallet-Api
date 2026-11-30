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

        private const string RegisterIfUnownedOrSameOwnerScript = """
            local current = redis.call('get', KEYS[1])
            if (not current) or (current == ARGV[1]) then
                redis.call('set', KEYS[1], ARGV[1], 'EX', tonumber(ARGV[2]))
                return 1
            end
            return 0
            """;

        public async Task RegisterAsync(string ret, Guid userId, CancellationToken ct = default)
            => await TryRegisterAsync(ret, userId, ct);

        public async Task<bool> TryRegisterAsync(string ret, Guid userId, CancellationToken ct = default)
        {
            var res = (int)await _multiplexer.GetDatabase().ScriptEvaluateAsync(
                RegisterIfUnownedOrSameOwnerScript,
                new RedisKey[] { KeyPrefix + ret.ToUpperInvariant() },
                new RedisValue[] { userId.ToString(), (int)Ttl.TotalSeconds });
            return res == 1;
        }

        public async Task<Guid?> PeekAsync(string ret, CancellationToken ct = default)
        {
            var value = await _multiplexer.GetDatabase().StringGetAsync(KeyPrefix + ret.ToUpperInvariant());
            if (value.IsNullOrEmpty)
                return null;
            return Guid.TryParse(value.ToString(), out var userId) ? userId : null;
        }

        public async Task<Guid?> ResolveAndConsumeAsync(string ret, CancellationToken ct = default)
        {
            // GETDEL: atomic read-and-delete, so the token cannot be replayed.
            var value = await _multiplexer.GetDatabase().StringGetDeleteAsync(KeyPrefix + ret.ToUpperInvariant());
            if (value.IsNullOrEmpty)
                return null;

            return Guid.TryParse(value.ToString(), out var userId) ? userId : null;
        }
    }
}
