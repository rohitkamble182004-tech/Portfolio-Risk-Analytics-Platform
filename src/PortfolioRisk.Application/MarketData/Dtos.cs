using System;

namespace PortfolioRisk.Application.MarketData;

/// <summary>
/// Represents a real-time or end-of-day quote for a financial instrument.
/// </summary>
public record QuoteDto
{
    /// <summary>The symbol (e.g., "AAPL", "BTCUSD").</summary>
    public string Symbol { get; init; } = string.Empty;

    /// <summary>The latest price.</summary>
    public decimal Price { get; init; }

    /// <summary>The currency (e.g., "USD", "EUR").</summary>
    public string Currency { get; init; } = string.Empty;

    /// <summary>The exchange or trading venue.</summary>
    public string Exchange { get; init; } = string.Empty;

    /// <summary>The UTC timestamp when the quote was as-of.</summary>
    public DateTimeOffset AsOfUtc { get; init; }

    /// <summary>The UTC timestamp when the data was retrieved.</summary>
    public DateTimeOffset RetrievedAtUtc { get; init; }

    /// <summary>The data status (Realtime|Delayed|EndOfDay|Historical|Cached|Unavailable).</summary>
    public string DataStatus { get; init; } = "Unavailable";

    /// <summary>The name of the data provider (e.g., "Finnhub", "YFinance").</summary>
    public string Provider { get; init; } = string.Empty;

    /// <summary>The provider's symbol mapping.</summary>
    public string ProviderSymbol { get; init; } = string.Empty;
}

/// <summary>
/// Represents a single OHLCV candle (open, high, low, close, volume) for a given interval.
/// </summary>
public record CandleDto
{
    /// <summary>The instrument symbol.</summary>
    public string Symbol { get; init; } = string.Empty;

    /// <summary>The candle interval (e.g., "1D", "1H", "15M").</summary>
    public string Interval { get; init; } = string.Empty;

    /// <summary>The opening price.</summary>
    public decimal Open { get; init; }

    /// <summary>The highest price.</summary>
    public decimal High { get; init; }

    /// <summary>The lowest price.</summary>
    public decimal Low { get; init; }

    /// <summary>The closing price.</summary>
    public decimal Close { get; init; }

    /// <summary>The trading volume.</summary>
    public long Volume { get; init; }

    /// <summary>The currency (e.g., "USD", "EUR").</summary>
    public string Currency { get; init; } = string.Empty;

    /// <summary>The UTC timestamp when the candle was as-of.</summary>
    public DateTimeOffset AsOfUtc { get; init; }

    /// <summary>The data status (Realtime|Delayed|EndOfDay|Historical|Cached|Unavailable).</summary>
    public string DataStatus { get; init; } = "Unavailable";

    /// <summary>The name of the data provider (e.g., "Finnhub", "YFinance").</summary>
    public string Provider { get; init; } = string.Empty;

    /// <summary>The provider's symbol mapping.</summary>
    public string ProviderSymbol { get; init; } = string.Empty;
}

/// <summary>
/// Represents the company profile / fundamental data for an instrument.
/// </summary>
public record ProfileDto
{
    /// <summary>The company name.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>The company description.</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>The sector (e.g., "Technology", "Healthcare").</summary>
    public string Sector { get; init; } = string.Empty;

    /// <summary>The industry (e.g., "Software", "Pharmaceuticals").</summary>
    public string Industry { get; init; } = string.Empty;

    /// <summary>The market capitalization.</summary>
    public decimal? MarketCap { get; init; }

    /// <summary>The currency.</summary>
    public string Currency { get; init; } = string.Empty;

    /// <summary>The exchange where the company is listed.</summary>
    public string Exchange { get; init; } = string.Empty;

    /// <summary>The UTC timestamp when the profile data was as-of.</summary>
    public DateTimeOffset AsOfUtc { get; init; }

    /// <summary>The data status (Realtime|Delayed|EndOfDay|Historical|Cached|Unavailable).</summary>
    public string DataStatus { get; init; } = "Unavailable";

    /// <summary>The name of the data provider (e.g., "Finnhub", "YFinance").</summary>
    public string Provider { get; init; } = string.Empty;

    /// <summary>The provider's symbol mapping.</summary>
    public string ProviderSymbol { get; init; } = string.Empty;
}

/// <summary>
/// Represents a single news item for a company or symbol.
/// </summary>
public record NewsItemDto
{
    /// <summary>The headline of the news item.</summary>
    public string Headline { get; init; } = string.Empty;

    /// <summary>A brief summary or excerpt.</summary>
    public string Summary { get; init; } = string.Empty;

    /// <summary>The URL to the full news article.</summary>
    public string Url { get; init; } = string.Empty;

    /// <summary>The source of the news (e.g., "Reuters", "Bloomberg", "Finnhub").</summary>
    public string Source { get; init; } = string.Empty;

    /// <summary>The UTC timestamp when the news was published.</summary>
    public DateTimeOffset PublishedAt { get; init; }

    /// <summary>The category or type of news (e.g., "Earnings", "Dividend", "Acquisition").</summary>
    public string Category { get; init; } = string.Empty;

    /// <summary>The data status (Realtime|Delayed|EndOfDay|Historical|Cached|Unavailable).</summary>
    public string DataStatus { get; init; } = "Unavailable";

    /// <summary>The name of the data provider (e.g., "Finnhub", "YFinance").</summary>
    public string Provider { get; init; } = string.Empty;

    /// <summary>The provider's symbol mapping.</summary>
    public string ProviderSymbol { get; init; } = string.Empty;
}