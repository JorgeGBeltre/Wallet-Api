using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace WalletApp.Application.Interfaces
{
    /// <summary>
    /// Provides current USD spot prices for the supported assets (keyed by ticker
    /// symbol, e.g. "BTC", "ETH", "SOL", "USDC"). Implementations should cache and
    /// degrade gracefully so a balance read never fails because of the price feed.
    /// </summary>
    public interface IPriceOracle
    {
        Task<IReadOnlyDictionary<string, decimal>> GetUsdPricesAsync(CancellationToken ct = default);
    }
}
