using Microsoft.EntityFrameworkCore;
using PortfolioRisk.Application.MarketData.Capabilities;
using PortfolioRisk.Infrastructure.MarketData.Capabilities;
using PortfolioRisk.Infrastructure.Persistence;

namespace PortfolioRisk.Infrastructure.MarketData.Capabilities;

/// <summary>
/// Provides capability lookup against the ProviderCapabilityRegistry database table.
/// </summary>
public class CapabilityRegistry : ICapabilityRegistry
{
    private readonly PortfolioRiskDbContext _db;

    public CapabilityRegistry(PortfolioRiskDbContext db)
    {
        _db = db;
    }

    public CapabilityResult CanServe(string provider, string dataType, string exchangeRegion)
    {
        var entry = _db.CapabilityEntities
            .FirstOrDefault(e => 
                e.Provider == provider && 
                e.ExchangeRegion == exchangeRegion);

        if (entry == null)
        {
            return new CapabilityResult
            {
                Verdict = CapabilityVerdict.Unsupported,
                Reason = $"No capability found for provider={provider}, region={exchangeRegion}"
            };
        }

        // Check entitlement tier
        if (entry.EntitlementTier == "premium" && !IsPremiumEntitled())
        {
            return new CapabilityResult
            {
                Verdict = CapabilityVerdict.EntitlementRequired,
                Reason = $"Premium entitlement required for {provider}/{dataType}/{exchangeRegion}"
            };
        }

        // Check availability based on data type
        bool available = dataType switch
        {
            "Quote" => entry.QuoteAvailable,
            "Historical" => entry.HistoricalAvailable,
            "Profile" => entry.FundamentalAvailable,
            "News" => entry.FundamentalAvailable, // Assuming news shares fundamental flag
            _ => false
        };

        if (!available)
        {
            return new CapabilityResult
            {
                Verdict = CapabilityVerdict.Unsupported,
                Reason = $"{dataType} not available for {provider}/{exchangeRegion} (free tier)"
            };
        }

        return new CapabilityResult
        {
            Verdict = CapabilityVerdict.Supported,
            Reason = $"Capability supported for {provider}/{dataType}/{exchangeRegion}"
        };
    }

    public double GetRateLimit(string provider, string dataType, string exchangeRegion)
    {
        var entry = _db.CapabilityEntities
            .FirstOrDefault(e =>
                e.Provider == provider &&
                e.ExchangeRegion == exchangeRegion);

        return entry?.RateLimitPerSecond ?? 1.0;
    }

    private bool IsPremiumEntitled()
    {
        // In a full implementation, this would check the user's entitlement/stamp
        // For now, return false to enforce free-tier restrictions as designed
        return false;
    }
}