using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Memory;
using WalletApp.Application.Interfaces;

namespace WalletApp.Infrastructure.Caching
{
    public class InMemoryCacheService : ICacheService
    {
        private readonly IMemoryCache _cache;

        public InMemoryCacheService(IMemoryCache cache)
        {
            _cache = cache;
        }

        public Task<T?> GetAsync<T>(string key, CancellationToken ct = default)
        {
            return Task.FromResult(_cache.TryGetValue(key, out T? value) ? value : default);
        }

        public Task SetAsync<T>(string key, T value, TimeSpan expiration, CancellationToken ct = default)
        {
            _cache.Set(key, value, expiration);
            return Task.CompletedTask;
        }
    }
}
