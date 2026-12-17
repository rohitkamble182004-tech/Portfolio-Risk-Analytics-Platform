using System.Text.Json;
using PortfolioRisk.Domain;
using PortfolioRisk.Domain.Identity;

namespace PortfolioRisk.Domain.RiskManagement;

public sealed class RiskHistory
{
    private RiskHistory() { }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OrganizationId { get; private set; }
    public Guid? PortfolioId { get; private set; }
    public Guid InitiatingUserId { get; private set; }
    public Guid RequestId { get; private set; }
    public Guid SourceRiskCalculationId { get; private set; }
    public Guid? SourceSimulationResultId { get; private set; }
    public string CalculationType { get; private set; } = string.Empty;
    public string Method { get; private set; } = string.Empty;
    public string Status { get; private set; } = RiskCalculationStatuses.Completed;
    public string RequestSnapshotJson { get; private set; } = "{}";
    public string RequestSnapshotHash { get; private set; } = string.Empty;
    public string ResultSnapshotJson { get; private set; } = "{}";
    public string CalculationVersion { get; private set; } = string.Empty;
    public string EngineVersion { get; private set; } = string.Empty;
    public string SimulationModel { get; private set; } = string.Empty;
    public string MarketDataSource { get; private set; } = string.Empty;
    public string MarketDataAsOfReference { get; private set; } = string.Empty;
    public bool MarketDataIsSynthetic { get; private set; }
    public int? RandomSeed { get; private set; }
    public int? ActualRandomSeed { get; private set; }
    public int DurationMs { get; private set; }
    public string WarningsJson { get; private set; } = "[]";
    public string ValidationErrorsJson { get; private set; } = "[]";
    public string CorrelationId { get; private set; } = string.Empty;
    public string TraceId { get; private set; } = string.Empty;
    public string TraceContext { get; private set; } = "{}";
    public string? TraceParent { get; private set; }
    public string? TraceState { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset CompletedAtUtc { get; private set; }
    public uint RowVersion { get; private set; }

    public static RiskHistory Create(
        Guid organizationId,
        Guid? portfolioId,
        Guid initiatingUserId,
        Guid requestId,
        Guid sourceRiskCalculationId,
        Guid? sourceSimulationResultId,
        string calculationType,
        string method,
        string requestSnapshotJson,
        string requestSnapshotHash,
        string resultSnapshotJson,
        string calculationVersion,
        string engineVersion,
        string simulationModel,
        string marketDataSource,
        string marketDataAsOfReference,
        bool marketDataIsSynthetic,
        int? randomSeed,
        int? actualRandomSeed,
        int durationMs,
        IReadOnlyList<string> warnings,
        IReadOnlyList<string> validationErrors,
        string correlationId,
        string traceId,
        string? traceContext,
        string? traceParent,
        string? traceState,
        DateTimeOffset createdAtUtc,
        DateTimeOffset completedAtUtc,
        string status = RiskCalculationStatuses.Completed,
        Guid? id = null)
    {
        if (organizationId == Guid.Empty) throw new DomainValidationException("OrganizationId is required.");
        if (initiatingUserId == Guid.Empty) throw new DomainValidationException("InitiatingUserId is required.");
        if (requestId == Guid.Empty) throw new DomainValidationException("RequestId is required.");
        if (sourceRiskCalculationId == Guid.Empty) throw new DomainValidationException("SourceRiskCalculationId is required.");
        if (string.IsNullOrWhiteSpace(requestSnapshotHash)) throw new DomainValidationException("RequestSnapshotHash is required.");

        return new RiskHistory
        {
            Id = id ?? Guid.NewGuid(),
            OrganizationId = organizationId,
            PortfolioId = portfolioId,
            InitiatingUserId = initiatingUserId,
            RequestId = requestId,
            SourceRiskCalculationId = sourceRiskCalculationId,
            SourceSimulationResultId = sourceSimulationResultId,
            CalculationType = Required(calculationType, nameof(calculationType), 64),
            Method = Required(method, nameof(method), 64),
            RequestSnapshotJson = SafeJson(requestSnapshotJson, "{}"),
            RequestSnapshotHash = Required(requestSnapshotHash, nameof(requestSnapshotHash), 128),
            ResultSnapshotJson = SafeJson(resultSnapshotJson, "{}"),
            CalculationVersion = Required(calculationVersion, nameof(calculationVersion), 128),
            EngineVersion = Required(engineVersion, nameof(engineVersion), 128),
            SimulationModel = Required(simulationModel, nameof(simulationModel), 128),
            MarketDataSource = Required(marketDataSource, nameof(marketDataSource), 128),
            MarketDataAsOfReference = Required(marketDataAsOfReference, nameof(marketDataAsOfReference), 256),
            MarketDataIsSynthetic = marketDataIsSynthetic,
            RandomSeed = randomSeed,
            ActualRandomSeed = actualRandomSeed,
            DurationMs = Math.Max(0, durationMs),
            WarningsJson = SerializeStrings(warnings),
            ValidationErrorsJson = SerializeStrings(validationErrors),
            CorrelationId = Truncate(correlationId, 128) ?? string.Empty,
            TraceId = Truncate(traceId, 128) ?? string.Empty,
            TraceContext = SafeJson(traceContext ?? "{}", "{}"),
            TraceParent = Truncate(traceParent, 256),
            TraceState = Truncate(traceState, 256),
            CreatedAtUtc = createdAtUtc.ToUniversalTime(),
            CompletedAtUtc = completedAtUtc.ToUniversalTime(),
            Status = Required(status, nameof(status), 32),
        };
    }

    private static string SafeJson(string? json, string fallback)
    {
        if (string.IsNullOrWhiteSpace(json)) return fallback;
        try { using var document = JsonDocument.Parse(json); return document.RootElement.GetRawText(); }
        catch (JsonException) { return fallback; }
    }

    private static string SerializeStrings(IReadOnlyList<string>? values)
    {
        var safe = values?.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v.Trim()).Take(100).ToList() ?? [];
        return JsonSerializer.Serialize(safe);
    }

    private static string Required(string value, string name, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value)) throw new DomainValidationException($"{name} is required.");
        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }

    private static string? Truncate(string? value, int maxLength) => value is null || value.Length <= maxLength ? value : value[..maxLength];
}
