using PortfolioRisk.Application.MarketData.Capabilities;

namespace PortfolioRisk.Application.MarketData.Capabilities;

/// <summary>
/// Queries the provider capability registry to determine if a given data type
/// can be served for a symbol, and what entitlement level is required.
/// </summary>
public interface ICapabilityRegistry
{
    /// <summary>
    /// Determines if the specified provider can serve the given data type for the symbol.
    /// </summary>
    /// <param name="provider">The data provider name (e.g., "Finnhub").</param>
    /// <param name="dataType">The type of data requested (Quote, Historical, Profile, News).</param>
    /// <param name="exchangeRegion">The instrument exchange/region (e.g., "US-Equity", "CRYPTO").</param>
    /// <returns>A <see cref="CapabilityResult"/> indicating verdict and reason.</returns>
    CapabilityResult CanServe(string provider, string dataType, string exchangeRegion);

    /// <summary>
    /// Gets the rate limit (requests per second) for the given provider/dataType/region combo.
    /// </summary>
    double GetRateLimit(string provider, string dataType, string exchangeRegion);
}