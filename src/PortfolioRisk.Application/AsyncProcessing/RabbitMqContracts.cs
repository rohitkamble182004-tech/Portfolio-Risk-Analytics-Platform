namespace PortfolioRisk.Application.AsyncProcessing;

public static class RabbitMqContracts
{
    public const string CommandsExchange = "portfolio-risk.commands";
    public const string EventsExchange = "portfolio-risk.events";
    public const string CommandsDlqExchange = "portfolio-risk.commands.dlx";
    public const string EventsDlqExchange = "portfolio-risk.events.dlx";
    public const string CommandsDlqQueue = "portfolio-risk.commands.dlq";
    public const string EventsDlqQueue = "portfolio-risk.events.dlq";
    public const string SimulationQueue = "portfolio-risk.simulation";
    public const string SimulationCompletedQueue = "portfolio-risk.simulation-completed"; // Phase4H `SimulationCompletedEvent`; minimal idempotent receipt consumer
    public const string RiskLimitQueue = "portfolio-risk.risk-limits"; // Phase4E `RiskLimitBreachedEvent`; no external notification consumer

    public const string RoutingSimulationRunMonteCarlo = "simulation.run-monte-carlo";
    public const string RoutingRiskRecalculatePortfolio = "risk.recalculate-portfolio";
    public const string RoutingRiskEvaluateLimits = "risk.evaluate-limits";
    public const string RoutingRecommendationGenerate = "recommendation.generate";
    public const string RoutingSimulationCompleted = "simulation.completed";
    public const string RoutingRiskCalculationCompleted = "risk.calculation-completed";
    public const string RoutingPortfolioChanged = "portfolio.changed";
    public const string RoutingHoldingChanged = "holding.changed";
    public const string RoutingRiskLimitBreached = "risk.limit-breached";
    public const string RoutingRecommendationGenerated = "recommendation.generated";
}
