namespace PortfolioRisk.Application.MarketData.Candles;

public enum CandleSeriesStatus
{
    Ok,
    Degraded,
    PremiumRequired,
    RateLimited,
    Unavailable
}

public sealed record CandleBar(DateOnly Date, decimal Open, decimal High, decimal Low, decimal Close, long Volume);

public sealed record CandleSeries(
    string Symbol,
    string Source,
    string Adjustment,
    string Currency,
    bool DelayedFlag,
    CandleSeriesStatus Status,
    IReadOnlyList<CandleBar> Bars,
    string? Reason = null);

public interface ICandleProvider
{
    string Name { get; }
    Task<CandleSeries> GetDailyAsync(string symbol, DateOnly from, DateOnly to, CancellationToken ct = default);
}

public interface ICandleProviderRouter
{
    Task<CandleSeries> GetDailyAsync(string symbol, DateOnly from, DateOnly to, CancellationToken ct = default);
}
