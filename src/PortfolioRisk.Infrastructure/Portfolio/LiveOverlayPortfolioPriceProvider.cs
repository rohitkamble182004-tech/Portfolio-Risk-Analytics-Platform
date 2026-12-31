using PortfolioRisk.Application.PortfolioValuation;
using PortfolioRisk.Application.PortfolioManagement;

namespace PortfolioRisk.Infrastructure.PortfolioManagement;

/// <summary>
/// Overlays in-memory live prices (same source as /valuation) over DB daily prices.
/// No fabricated prices: only real observed ticks/prices are overlaid.
/// </summary>
public sealed class LiveOverlayPortfolioPriceProvider(
    IPortfolioPriceProvider inner,
    IPortfolioLivePriceStore? livePrices) : IPortfolioPriceProvider
{
    public async Task<IReadOnlyDictionary<string, decimal>> GetLatestPricesAsync(
        IReadOnlyList<string> tickers,
        CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        if (tickers.Count == 0) return result;

        var missing = new List<string>();
        foreach (var raw in tickers)
        {
            var ticker = (raw ?? string.Empty).Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(ticker)) continue;
            var live = livePrices?.TryGet(ticker);
            if (live is not null && live.Price > 0m)
            {
                result[ticker] = live.Price;
                continue;
            }
            missing.Add(ticker);
        }

        if (missing.Count > 0)
        {
            var fallback = await inner.GetLatestPricesAsync(missing, cancellationToken).ConfigureAwait(false);
            foreach (var kv in fallback)
                result.TryAdd((kv.Key ?? string.Empty).Trim().ToUpperInvariant(), kv.Value);
        }

        return result;
    }
}
