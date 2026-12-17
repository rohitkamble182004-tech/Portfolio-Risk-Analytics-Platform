namespace PortfolioRisk.Application.RiskOrchestration;

public sealed record RiskRequestContext(
    string? CorrelationId = null,
    string? TraceId = null,
    string? IpAddress = null,
    string? UserAgent = null,
    string? TraceParent = null,
    string? TraceState = null,
    string? TraceContext = null);

public sealed record RiskRequest(
    List<string> Tickers,
    List<decimal> Weights,
    decimal PortfolioValue = 100_000m,
    decimal ConfidenceLevel = 0.95m,
    int TimeHorizon = 1,
    int LookbackDays = 252,
    string Method = "historical",
    Guid? PortfolioId = null,
    decimal RiskFreeRate = 0.05m,
    decimal MinimumAcceptableReturn = 0.05m);

public sealed record VaRResult(
    double VarPct,
    double VarDollar,
    decimal ConfidenceLevel,
    int TimeHorizon,
    string Method);

public sealed record CVaRResult(
    double CvarPct,
    double CvarDollar,
    decimal ConfidenceLevel,
    int TimeHorizon);

public sealed record RiskMetrics(
    VaRResult Var,
    CVaRResult Cvar,
    double? SharpeRatio,
    double? SortinoRatio,
    double? MaxDrawdown,
    double? AnnualizedReturn,
    double? AnnualizedVolatility,
    double? Beta,
    List<List<double>>? CorrelationMatrix,
    List<string> Tickers);

public sealed record SimulationRequest(
    List<string> Tickers,
    List<decimal> Weights,
    decimal PortfolioValue = 100_000m,
    int NumSimulations = 10_000,
    int TimeHorizon = 252,
    int LookbackDays = 252,
    decimal ConfidenceLevel = 0.95m,
    int? RandomSeed = null,
    Guid? PortfolioId = null,
    decimal RiskFreeRate = 0.05m,
    decimal MinimumAcceptableReturn = 0.05m);

public sealed record PercentileResult(
    double P5,
    double P10,
    double P25,
    double P50,
    double P75,
    double P90,
    double P95);

public sealed record SimulationResult(
    int NumSimulations,
    int TimeHorizon,
    double InitialValue,
    PercentileResult FinalValues,
    double VarDollar,
    double CvarDollar,
    double ProbabilityOfLoss,
    double ExpectedFinalValue,
    List<List<double>>? PathsSample);

public sealed record SimulationDefaults(
    int NumSimulations,
    int MaxSimulations,
    int TimeHorizon,
    decimal ConfidenceLevel);

public sealed record RiskMethodInfo(string Id, string Description);

public sealed record RiskMethods(List<RiskMethodInfo> Methods);

public static class RiskAuditActions
{
    public const string RiskCalculationRequested = "risk.calculation.requested";
    public const string RiskCalculationCompleted = "risk.calculation.completed";
    public const string RiskCalculationFailed = "risk.calculation.failed";
    public const string SimulationRequested = "simulation.requested";
    public const string SimulationCompleted = "simulation.completed";
    public const string SimulationFailed = "simulation.failed";
}

public sealed class RiskValidationException(string message, IReadOnlyList<string>? validationErrors = null) : Exception(message)
{
    public string ErrorCode { get; } = "validation_error";
    public IReadOnlyList<string> ValidationErrors { get; } = validationErrors ?? [message];
}

public sealed class RiskInsufficientDataException(string message) : Exception(message)
{
    public string ErrorCode { get; } = "insufficient_data";
}

public sealed class RiskCalculationFailedException(string message, string errorCode = "calculation_failed") : Exception(message)
{
    public string ErrorCode { get; } = errorCode;
}

public sealed class RiskNotFoundException(string message = "Portfolio not found.") : Exception(message)
{
    public string ErrorCode { get; } = "not_found";
}

public sealed class RiskForbiddenException(string message = "You do not have permission for this operation.", string errorCode = "forbidden") : Exception(message)
{
    public string ErrorCode { get; } = errorCode;
}
