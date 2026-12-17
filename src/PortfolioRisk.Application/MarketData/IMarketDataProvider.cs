namespace PortfolioRisk.Application.MarketData;

/// <summary>
/// Provides real-time or end-of-day quote data for a financial instrument.
/// </summary>
public interface IMarketDataProvider
{
    /// <summary>
    /// Gets the latest quote for a single instrument.
    /// </summary>
    /// <param name="symbol">The instrument symbol (e.g., "AAPL", "BTCUSD").</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A <see cref="QuoteDto"/> containing the latest quote data.</returns>
    Task<QuoteDto> GetQuoteAsync(string symbol, CancellationToken cancellationToken = default);
}

/// <summary>
/// Provides historical OHLCV (candle) data for a financial instrument.
/// </summary>
public interface IHistoricalDataProvider
{
    /// <summary>
    /// Gets OHLCV candle data for a given symbol and interval.
    /// </summary>
    /// <param name="symbol">The instrument symbol.</param>
    /// <param name="interval">The candle interval (e.g., "1D", "1H", "15M").</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A <see cref="CandleDto"/> containing the candle data.</returns>
    Task<CandleDto> GetCandleAsync(string symbol, string interval, CancellationToken cancellationToken = default);
}

/// <summary>
/// Provides fundamental/company profile data.
/// </summary>
public interface IFundamentalDataProvider
{
    /// <summary>
    /// Gets the company profile/fundamental data for a given symbol.
    /// </summary>
    /// <param name="symbol">The instrument symbol.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A <see cref="ProfileDto"/> containing fundamental data.</returns>
    Task<ProfileDto> GetProfileAsync(string symbol, CancellationToken cancellationToken = default);
}

/// <summary>
/// Provides market news data.
/// </summary>
public interface INewsDataProvider
{
    /// <summary>
    /// Gets market news for a given symbol or company.
    /// </summary>
    /// <param name="symbol">The instrument symbol or company name.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A <see cref="NewsItemDto"/> containing news data.</returns>
    Task<NewsItemDto> GetNewsAsync(string symbol, CancellationToken cancellationToken = default);
}