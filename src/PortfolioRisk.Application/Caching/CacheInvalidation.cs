namespace PortfolioRisk.Application.Caching;

public static class CacheInvalidation
{
    public static Task InvalidateMarketDataAsync(
        this ICacheService cache,
        string source,
        string ticker,
        int lookback,
        string asOf,
        bool isSynthetic = false,
        CancellationToken cancellationToken = default) =>
        cache.RemoveAsync(CacheKeyBuilder.MarketDataKey(source, ticker, lookback, asOf, isSynthetic), cancellationToken);
}
