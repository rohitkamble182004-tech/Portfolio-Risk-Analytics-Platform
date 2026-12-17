namespace PortfolioRisk.Application.Caching;

public sealed class CachePolicy
{
    public const string SectionName = "Cache";

    /// <summary>ASP.NET Core acceleration only. FastAPI cache settings are unchanged.</summary>
    public bool Enabled { get; set; } = true;
    public string EngineVersion { get; set; } = "1.0.0-phase2";
    public bool RiskCacheEnabled { get; set; } = true;
    public bool SimulationCacheEnabled { get; set; } = true;

    public int RiskCacheTtlSeconds { get; set; } = 60;
    public int SimulationCacheTtlSeconds { get; set; } = 600;
    public int MarketDataCacheTtlSeconds { get; set; } = 300;

    /// <summary>Seeded simulations bypass cache unless this explicit policy and key inclusion are both active.</summary>
    public bool CacheSeededSimulation { get; set; }

    public int LockExpirySeconds { get; set; } = 30;
    public int LockWaitSeconds { get; set; } = 10;
    public int LockPollIntervalMilliseconds { get; set; } = 50;
    public int RegistryTtlSeconds { get; set; } = 3_600;
}
