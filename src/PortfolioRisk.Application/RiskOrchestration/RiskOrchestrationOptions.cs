namespace PortfolioRisk.Application.RiskOrchestration;

public sealed class RiskOrchestrationOptions
{
    public const string SectionName = "RiskOrchestration";

    public int DefaultSimulations { get; set; } = 10_000;
    public int MaxSimulations { get; set; } = 100_000;
    public int DefaultTimeHorizon { get; set; } = 1;
    public decimal DefaultConfidenceLevel { get; set; } = 0.95m;
    public int RiskCalculationRetentionDays { get; set; } = 365;
}
