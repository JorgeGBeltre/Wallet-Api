using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using WalletApp.Application.Interfaces;

namespace WalletApp.Infrastructure.External.Yields
{
    /// <summary>
    /// DeFi yield feed backed by the free DeFiLlama pools API (no API key).
    /// The upstream payload lists thousands of pools across every chain, so this
    /// implementation streams and deserializes with System.Text.Json and
    /// immediately filters down to a small, curated set of well-known Ethereum
    /// projects rather than materializing the full response in memory longer
    /// than necessary.
    ///
    /// Results are cached process-wide for <see cref="CacheTtl"/>. On any failure
    /// (network, parse) this returns an EMPTY list and logs a warning — it never
    /// fabricates APYs, so a feed outage just means no yield cards are shown.
    /// </summary>
    public sealed class DeFiLlamaYieldFeed : IYieldFeed
    {
        private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(5);

        // Curated, stable set of well-known Ethereum projects. Keeps the feed
        // small and predictable instead of surfacing arbitrary/unvetted pools.
        private static readonly HashSet<string> CuratedProjects = new(StringComparer.OrdinalIgnoreCase)
        {
            "lido",
            "rocket-pool",
            "aave-v3",
            "compound-v3",
            "ethena-usde",
        };

        private const int TopN = 6;
        private const string TargetChain = "Ethereum";

        private const string CacheKey = "YieldFeed:TopYields";
        private static readonly SemaphoreSlim Gate = new(1, 1);

        private readonly HttpClient _httpClient;
        private readonly ICacheService _cacheService;
        private readonly ILogger<DeFiLlamaYieldFeed> _logger;

        public DeFiLlamaYieldFeed(HttpClient httpClient, ICacheService cacheService, ILogger<DeFiLlamaYieldFeed> logger)
        {
            _httpClient = httpClient;
            _cacheService = cacheService;
            _logger = logger;
        }

        public async Task<IReadOnlyList<YieldPool>> GetTopYieldsAsync(CancellationToken ct = default)
        {
            var cached = await _cacheService.GetAsync<List<YieldPool>>(CacheKey, ct);
            if (cached is not null)
                return cached;

            await Gate.WaitAsync(ct);
            try
            {
                cached = await _cacheService.GetAsync<List<YieldPool>>(CacheKey, ct);
                if (cached is not null)
                    return cached;

                var pools = await FetchAndCurateAsync(ct);
                await _cacheService.SetAsync(CacheKey, pools, CacheTtl, ct);
                return pools;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "DeFiLlama yield feed failed; returning empty yields list.");
                // Return empty list if there's no cache or the API failed
                return Array.Empty<YieldPool>();
            }
            finally
            {
                Gate.Release();
            }
        }

        private async Task<IReadOnlyList<YieldPool>> FetchAndCurateAsync(CancellationToken ct)
        {
            using var stream = await _httpClient.GetStreamAsync("pools", ct);
            var payload = await JsonSerializer.DeserializeAsync<PoolsResponse>(stream, JsonOptions, ct);

            if (payload?.Data is null)
                return Array.Empty<YieldPool>();

            // Filter first so we never hold more curated candidates than needed,
            // then take the top-N by TVL among them.
            var curated = payload.Data
                .Where(p =>
                    string.Equals(p.Chain, TargetChain, StringComparison.OrdinalIgnoreCase) &&
                    p.Project is not null && CuratedProjects.Contains(p.Project) &&
                    p.Apy is > 0 &&
                    p.Symbol is not null)
                .OrderByDescending(p => p.TvlUsd)
                .Take(TopN)
                .Select(p => new YieldPool(p.Project!, p.Symbol!, (decimal)p.Apy!.Value, p.Chain!))
                .ToList();

            return curated;
        }

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true,
        };

        private sealed class PoolsResponse
        {
            [JsonPropertyName("status")]
            public string? Status { get; set; }

            [JsonPropertyName("data")]
            public List<PoolEntry>? Data { get; set; }
        }

        private sealed class PoolEntry
        {
            [JsonPropertyName("chain")]
            public string? Chain { get; set; }

            [JsonPropertyName("project")]
            public string? Project { get; set; }

            [JsonPropertyName("symbol")]
            public string? Symbol { get; set; }

            [JsonPropertyName("apy")]
            public double? Apy { get; set; }

            [JsonPropertyName("tvlUsd")]
            public double TvlUsd { get; set; }
        }
    }
}
