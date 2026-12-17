namespace PortfolioRisk.Domain;

public sealed class RiskCalculation
{
    private RiskCalculation()
    {
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OrganizationId { get; private set; }
    public Guid? PortfolioId { get; private set; }
    public Guid RequestId { get; private set; }
    public string CorrelationId { get; private set; } = string.Empty;
    public string TraceId { get; private set; } = string.Empty;
    public string CalculationType { get; private set; } = string.Empty;
    public string Method { get; private set; } = string.Empty;
    public string Status { get; private set; } = RiskCalculationStatuses.Requested;
    public string CalculationVersion { get; private set; } = string.Empty;
    public string EngineVersion { get; private set; } = string.Empty;
    public string SimulationModel { get; private set; } = "NONE";
    public string InputSnapshotJson { get; private set; } = "{}";
    public string InputSnapshotHash { get; private set; } = string.Empty;
    public string HoldingsWeightsSnapshotJson { get; private set; } = "[]";
    public string MarketDataSource { get; private set; } = string.Empty;
    public string MarketDataAsOfReference { get; private set; } = string.Empty;
    public bool MarketDataIsSynthetic { get; private set; }
    public decimal ConfidenceLevel { get; private set; }
    public int TimeHorizon { get; private set; }
    public int LookbackDays { get; private set; }
    public decimal PortfolioValue { get; private set; }
    public decimal RiskFreeRate { get; private set; }
    public decimal MinimumAcceptableReturn { get; private set; }
    public int? RandomSeed { get; private set; }
    public string? ResultJson { get; private set; }
    public string WarningsJson { get; private set; } = "[]";
    public string ValidationErrorsJson { get; private set; } = "[]";
    public int DurationMs { get; private set; }
    public Guid InitiatingUserId { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CompletedAtUtc { get; private set; }
    public string? FailureCode { get; private set; }
    public string? SafeError { get; private set; }

    public static RiskCalculation Create(
        Guid organizationId,
        Guid? portfolioId,
        Guid requestId,
        string correlationId,
        string traceId,
        string calculationType,
        string method,
        string calculationVersion,
        string inputSnapshotJson,
        string inputSnapshotHash,
        string holdingsWeightsSnapshotJson,
        string marketDataSource,
        string marketDataAsOfReference,
        bool marketDataIsSynthetic,
        decimal confidenceLevel,
        int timeHorizon,
        int lookbackDays,
        decimal portfolioValue,
        decimal riskFreeRate,
        decimal minimumAcceptableReturn,
        int? randomSeed,
        Guid initiatingUserId,
        DateTimeOffset createdAtUtc,
        string simulationModel = "NONE",
        string engineVersion = "unknown")
    {
        return new RiskCalculation
        {
            OrganizationId = organizationId,
            PortfolioId = portfolioId,
            RequestId = requestId,
            CorrelationId = Truncate(correlationId, 128) ?? string.Empty,
            TraceId = Truncate(traceId, 128) ?? string.Empty,
            CalculationType = Required(calculationType, nameof(calculationType), 64),
            Method = Required(method, nameof(method), 64),
            CalculationVersion = Required(calculationVersion, nameof(calculationVersion), 128),
            EngineVersion = Required(engineVersion, nameof(engineVersion), 128),
            SimulationModel = Required(simulationModel, nameof(simulationModel), 128),
            InputSnapshotJson = SafeJson(inputSnapshotJson, "{}"),
            InputSnapshotHash = Required(inputSnapshotHash, nameof(inputSnapshotHash), 128),
            HoldingsWeightsSnapshotJson = SafeJson(holdingsWeightsSnapshotJson, "[]"),
            MarketDataSource = Required(marketDataSource, nameof(marketDataSource), 128),
            MarketDataAsOfReference = Required(marketDataAsOfReference, nameof(marketDataAsOfReference), 256),
            MarketDataIsSynthetic = marketDataIsSynthetic,
            ConfidenceLevel = confidenceLevel,
            TimeHorizon = timeHorizon,
            LookbackDays = lookbackDays,
            PortfolioValue = portfolioValue,
            RiskFreeRate = riskFreeRate,
            MinimumAcceptableReturn = minimumAcceptableReturn,
            RandomSeed = randomSeed,
            InitiatingUserId = initiatingUserId,
            CreatedAtUtc = createdAtUtc.ToUniversalTime(),
        };
    }

    public void SetMarketDataProvenance(string source, string asOfReference, bool isSynthetic)
    {
        MarketDataSource = Required(source, nameof(source), 128);
        MarketDataAsOfReference = Required(asOfReference, nameof(asOfReference), 256);
        MarketDataIsSynthetic = isSynthetic;
    }

    public void MarkCompleted(string engineVersion, string calculationVersion, string resultJson, IReadOnlyList<string> warnings, IReadOnlyList<string> validationErrors, int durationMs, string simulationModel, DateTimeOffset completedAtUtc, int? randomSeed = null, string? inputSnapshotHash = null, string? inputSnapshotJson = null, string? holdingsWeightsSnapshotJson = null, string? marketDataAsOfReference = null, string? marketDataSource = null, bool? marketDataIsSynthetic = null)
    {
        Status = RiskCalculationStatuses.Completed;
        EngineVersion = Required(engineVersion, nameof(engineVersion), 128);
        CalculationVersion = Required(calculationVersion, nameof(calculationVersion), 128);
        ResultJson = SafeJson(resultJson, "{}");
        WarningsJson = SerializeStrings(warnings);
        ValidationErrorsJson = SerializeStrings(validationErrors);
        DurationMs = Math.Max(0, durationMs);
        SimulationModel = Required(simulationModel, nameof(simulationModel), 128);
        CompletedAtUtc = completedAtUtc.ToUniversalTime();
        FailureCode = null;
        SafeError = null;
        if (randomSeed.HasValue) RandomSeed = randomSeed.Value;
        if (inputSnapshotHash is not null) InputSnapshotHash = Truncate(inputSnapshotHash, 128) ?? InputSnapshotHash;
        if (inputSnapshotJson is not null) InputSnapshotJson = SafeJson(inputSnapshotJson, InputSnapshotJson);
        if (holdingsWeightsSnapshotJson is not null) HoldingsWeightsSnapshotJson = SafeJson(holdingsWeightsSnapshotJson, HoldingsWeightsSnapshotJson);
        if (marketDataAsOfReference is not null) MarketDataAsOfReference = Truncate(marketDataAsOfReference, 256) ?? MarketDataAsOfReference;
        if (marketDataSource is not null) MarketDataSource = Truncate(marketDataSource, 128) ?? MarketDataSource;
        if (marketDataIsSynthetic.HasValue) MarketDataIsSynthetic = marketDataIsSynthetic.Value;
    }

    public void MarkFailed(string failureCode, string safeError, IReadOnlyList<string> validationErrors, IReadOnlyList<string> warnings, int durationMs, DateTimeOffset completedAtUtc)
    {
        Status = RiskCalculationStatuses.Failed;
        ResultJson = null;
        FailureCode = Required(failureCode, nameof(failureCode), 128);
        SafeError = Required(safeError, nameof(safeError), 512);
        ValidationErrorsJson = SerializeStrings(validationErrors);
        WarningsJson = SerializeStrings(warnings);
        DurationMs = Math.Max(0, durationMs);
        CompletedAtUtc = completedAtUtc.ToUniversalTime();
    }

    public static string SerializeStrings(IReadOnlyList<string>? values)
    {
        var safe = values?.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v.Trim()).Take(100).ToList() ?? [];
        return System.Text.Json.JsonSerializer.Serialize(safe);
    }

    private static string SafeJson(string? json, string fallback)
    {
        if (string.IsNullOrWhiteSpace(json)) return fallback;
        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(json);
            return document.RootElement.GetRawText();
        }
        catch (System.Text.Json.JsonException)
        {
            return fallback;
        }
    }

    private static string Required(string value, string name, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("Value is required.", name);
        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }

    private static string? Truncate(string? value, int maxLength) => value is null || value.Length <= maxLength ? value : value[..maxLength];
}

public static class RiskCalculationStatuses
{
    public const string Requested = "requested";
    public const string Completed = "completed";
    public const string Failed = "failed";
}

public sealed class SimulationResult
{
    private SimulationResult()
    {
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid RiskCalculationId { get; private set; }
    public Guid OrganizationId { get; private set; }
    public int NumSimulations { get; private set; }
    public int TimeHorizon { get; private set; }
    public decimal InitialValue { get; private set; }
    public string FinalValuesJson { get; private set; } = "{}";
    public decimal VarDollar { get; private set; }
    public decimal CVarDollar { get; private set; }
    public decimal ProbabilityOfLoss { get; private set; }
    public decimal ExpectedFinalValue { get; private set; }
    public string PathsSampleJson { get; private set; } = "[]";
    public int ActualRandomSeed { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; } = DateTimeOffset.UtcNow;

    public static SimulationResult Create(
        Guid riskCalculationId,
        Guid organizationId,
        int numSimulations,
        int timeHorizon,
        decimal initialValue,
        string finalValuesJson,
        decimal varDollar,
        decimal cVarDollar,
        decimal probabilityOfLoss,
        decimal expectedFinalValue,
        string pathsSampleJson,
        int actualRandomSeed,
        DateTimeOffset createdAtUtc)
    {
        return new SimulationResult
        {
            RiskCalculationId = riskCalculationId,
            OrganizationId = organizationId,
            NumSimulations = numSimulations,
            TimeHorizon = timeHorizon,
            InitialValue = initialValue,
            FinalValuesJson = finalValuesJson,
            VarDollar = varDollar,
            CVarDollar = cVarDollar,
            ProbabilityOfLoss = probabilityOfLoss,
            ExpectedFinalValue = expectedFinalValue,
            PathsSampleJson = pathsSampleJson,
            ActualRandomSeed = actualRandomSeed,
            CreatedAtUtc = createdAtUtc.ToUniversalTime(),
        };
    }
}
