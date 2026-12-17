using System;

namespace PortfolioRisk.Application.MarketData.Capabilities;

/// <summary>
/// Represents a capability entry in the provider registry,
/// mapping an instrument-type and data-type to provider coverage.
/// </summary>
public record CapabilityDto
{
    /// <summary>The data provider (e.g., "Finnhub", "YFinance").</summary>
    public string Provider { get; init; } = string.Empty;

    /// <summary>The instrument type/exchange region (e.g., "US-Equity", "CRYPTO").</summary>
    public string ExchangeRegion { get; init; } = string.Empty;

    /// <summary>Whether quote data is available from this provider for this region.</summary>
    public bool QuoteAvailable { get; init; }

    /// <summary>Whether historical OHLCV data is available.</summary>
    public bool HistoricalAvailable { get; init; }

    /// <summary>Whether fundamental/profile data is available.</summary>
    public bool FundamentalAvailable { get; init; }

    /// <summary>The frequency of historical data (e.g., "1D", "1H", "1M").</summary>
    public string Frequency { get; init; } = string.Empty;

    /// <summary>The entitlement tier required (free or premium).</summary>
    public string EntitlementTier { get; init; } = "free";

    /// <summary>Notes about licensing restrictions.</summary>
    public string LicensingNotes { get; init; } = string.Empty;

    /// <summary>The rate limit for this provider/data-type combination (requests per second).</summary>
    public double RateLimitPerSecond { get; init; }
}

/// <summary>
/// Verdict from CanServe query.
/// </summary>
public enum CapabilityVerdict
{
    /// <summary>The provider can serve this request.</summary>
    Supported,

    /// <summary>The provider can serve but requires premium entitlement.</summary>
    EntitlementRequired,

    /// <summary>The provider cannot serve this request.</summary>
    Unsupported
}

/// <summary>
/// Result of a CanServe query, including the verdict and optional message.
/// </summary>
public record CapabilityResult
{
    /// <summary>The verdict.</summary>
    public CapabilityVerdict Verdict { get; init; }

    /// <summary>Human-readable explanation.</summary>
    public string? Reason { get; init; }
}