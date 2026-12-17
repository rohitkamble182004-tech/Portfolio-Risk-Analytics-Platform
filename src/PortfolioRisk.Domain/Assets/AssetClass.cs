namespace PortfolioRisk.Domain.Assets;

/// <summary>Asset classes supported by the global (non-tenant-owned) instrument universe.</summary>
public enum AssetClass
{
    Equity,
    Etf,
    MutualFund,
    FixedIncome,
    Commodity,
    Forex,
    Crypto,
    Reit
}
