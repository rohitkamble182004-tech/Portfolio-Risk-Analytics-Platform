using System;

namespace PortfolioRisk.Infrastructure.MarketData.Capabilities;

/// <summary>
/// Database entity for provider capability registry.
/// </summary>
public class CapabilityEntity
{
    /// <summary>Primary key.</summary>
    public int Id { get; set; }

    /// <summary>The data provider (e.g., "Finnhub").</summary>
    public string Provider { get; set; } = string.Empty;

    /// <summary>The instrument type/exchange region (e.g., "US-Equity", "CRYPTO").</summary>
    public string ExchangeRegion { get; set; } = string.Empty;

    /// <summary>Whether quote data is available.</summary>
    public bool QuoteAvailable { get; set; }

    /// <summary>Whether historical OHLCV data is available.</summary>
    public bool HistoricalAvailable { get; set; }

    /// <summary>Whether fundamental/profile data is available.</summary>
    public bool FundamentalAvailable { get; set; }

    /// <summary>The frequency of historical data.</summary>
    public string Frequency { get; set; } = string.Empty;

    /// <summary>The entitlement tier required (free or premium).</summary>
    public string EntitlementTier { get; set; } = "free";

    /// <summary>Notes about licensing restrictions.</summary>
    public string LicensingNotes { get; set; } = string.Empty;

    /// <summary>The rate limit for this provider/data-type combination (requests per second).</summary>
    public double RateLimitPerSecond { get; set; }
}