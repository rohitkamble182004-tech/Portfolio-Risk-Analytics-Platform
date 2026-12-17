namespace PortfolioRisk.Application.RiskOrchestration;

public sealed record RiskPriceSeries(string Ticker, List<string> Dates, List<double> Prices);

public sealed record RiskHoldingInput(string Ticker, double Weight, double Quantity = 1d, double CurrentPrice = 1d);

public sealed record RiskMarketDataSnapshot(
    List<RiskPriceSeries> PriceSeries,
    string Source,
    string AsOfReference,
    bool IsSynthetic);

public interface IRiskMarketDataProvider
{
    Task<RiskMarketDataSnapshot> GetPriceHistoryAsync(
        IReadOnlyList<string> tickers,
        int lookbackDays,
        CancellationToken cancellationToken = default);
}

public sealed record RiskEngineMetadata(
    string RequestId,
    string CorrelationId,
    string EngineVersion,
    string CalculationVersion,
    string SimulationModel,
    int DurationMs,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> ValidationErrors);

public sealed record RiskEngineInput(
    string RequestId,
    string CorrelationId,
    string OrganizationId,
    string PortfolioId,
    string CalculationVersion,
    string InputSnapshotHash,
    string Currency = "USD",
    double PortfolioValue = 100_000d,
    int LookbackDays = 252,
    double RiskFreeRate = 0.05d,
    double MinimumAcceptableReturn = 0.05d,
    string MarketDataSource = "daily_prices",
    string MarketDataAsOfReference = "",
    bool MarketDataIsSynthetic = false);

public sealed record RiskCalculationEngineRequest(
    RiskEngineInput Base,
    List<RiskHoldingInput> Holdings,
    List<RiskPriceSeries> PriceHistory,
    double ConfidenceLevel,
    int TimeHorizon,
    string Method);

public sealed record RiskCalculationEngineResponse(
    RiskEngineMetadata Metadata,
    double VarPct,
    double VarDollar,
    double CvarPct,
    double CvarDollar,
    double? AnnualizedReturn,
    double? AnnualizedVolatility,
    double? SharpeRatio,
    double? SortinoRatio,
    double? MaxDrawdown,
    List<List<double>> CorrelationMatrix,
    List<string> Tickers);

public sealed record SimulationEngineRequest(
    RiskEngineInput Base,
    List<RiskHoldingInput> Holdings,
    List<RiskPriceSeries> PriceHistory,
    int NumSimulations,
    int TimeHorizon,
    int? RandomSeed,
    double ConfidenceLevel,
    string SimulationModel = "CORRELATED_ARITHMETIC_NORMAL_V1");

public sealed record SimulationEngineResponse(
    RiskEngineMetadata Metadata,
    PercentileResult FinalValues,
    double VarDollar,
    double CvarDollar,
    double ProbabilityOfLoss,
    double ExpectedFinalValue,
    List<List<double>> SampledPaths,
    int ActualRandomSeed,
    double InitialValue,
    int NumSimulations,
    int TimeHorizon);

public interface IRiskCalculationEngine
{
    Task<RiskCalculationEngineResponse> CalculateRiskAsync(RiskCalculationEngineRequest request, CancellationToken cancellationToken = default);

    Task<SimulationEngineResponse> RunMonteCarloAsync(SimulationEngineRequest request, CancellationToken cancellationToken = default);
}
