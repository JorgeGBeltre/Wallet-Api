using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace WalletApp.Application.Interfaces
{
    /// <summary>
    /// A single curated DeFi yield opportunity (a liquidity/staking pool) surfaced
    /// to the app's "Descubrir" (Explorer) screen.
    /// </summary>
    public record YieldPool(string Project, string Symbol, decimal ApyPercent, string Chain);

    /// <summary>
    /// Provides a small, curated list of the highest-TVL DeFi yield opportunities
    /// among well-known projects. Implementations should cache and degrade
    /// gracefully so a feed outage never breaks the caller — return an empty list
    /// rather than fabricating APYs.
    /// </summary>
    public interface IYieldFeed
    {
        Task<IReadOnlyList<YieldPool>> GetTopYieldsAsync(CancellationToken ct = default);
    }
}
