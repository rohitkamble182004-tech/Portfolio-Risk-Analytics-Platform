using PortfolioRisk.Domain.Identity;

namespace PortfolioRisk.Domain.RiskManagement;

public sealed class RiskLimitBreach
{
    private RiskLimitBreach() { }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OrganizationId { get; private set; }
    public Guid PortfolioId { get; private set; }
    public Guid RiskLimitId { get; private set; }
    public Guid RiskHistoryId { get; private set; }
    public Guid SourceRiskCalculationId { get; private set; }
    public Guid RequestId { get; private set; }
    public Guid InitiatingUserId { get; private set; }
    public string LimitName { get; private set; } = string.Empty;
    public string LimitType { get; private set; } = RiskLimitTypes.VaR;
    public string Metric { get; private set; } = string.Empty;
    public decimal ActualValue { get; private set; }
    public decimal Threshold { get; private set; }
    public string ComparisonOperator { get; private set; } = RiskLimitOperators.GreaterThan;
    public string Severity { get; private set; } = RiskLimitSeverities.Warning;
    public string Scope { get; private set; } = RiskLimitScopes.Portfolio;
    public string CalculationType { get; private set; } = string.Empty;
    public string Method { get; private set; } = string.Empty;
    public string SafeMessage { get; private set; } = string.Empty;
    public string FailureCode { get; private set; } = string.Empty;
    public string CorrelationId { get; private set; } = string.Empty;
    public string TraceId { get; private set; } = string.Empty;
    public string TraceContext { get; private set; } = "{}";
    public string? TraceParent { get; private set; }
    public string? TraceState { get; private set; }
    public string IdempotencyKey { get; private set; } = string.Empty;
    public DateTimeOffset OccurredAtUtc { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public uint RowVersion { get; private set; }

    public static RiskLimitBreach Create(
        RiskLimit limit,
        RiskHistory history,
        string metric,
        decimal actualValue,
        string safeMessage,
        DateTimeOffset occurredAtUtc,
        Guid? id = null)
    {
        var organizationId = history.OrganizationId;
        var portfolioId = history.PortfolioId ?? Guid.Empty;
        if (portfolioId == Guid.Empty) throw new DomainValidationException("PortfolioId is required for risk-limit breach.");
        var key = $"risk.limit.breached:{organizationId:D}:{portfolioId:D}:{history.SourceRiskCalculationId:D}:{limit.Id:D}:{metric}";
        var now = occurredAtUtc.ToUniversalTime();
        return new RiskLimitBreach
        {
            Id = id ?? Guid.NewGuid(),
            OrganizationId = organizationId,
            PortfolioId = portfolioId,
            RiskLimitId = limit.Id,
            RiskHistoryId = history.Id,
            SourceRiskCalculationId = history.SourceRiskCalculationId,
            RequestId = history.RequestId,
            InitiatingUserId = history.InitiatingUserId,
            LimitName = Required(MessageSerializationSafe(limit.Name), nameof(limit.Name), 128),
            LimitType = limit.LimitType,
            Metric = Required(MessageSerializationSafe(metric), nameof(metric), 128), // safe event field; no secrets
            ActualValue = actualValue,
            Threshold = limit.Threshold,
            ComparisonOperator = limit.ComparisonOperator,
            Severity = limit.Severity,
            Scope = limit.Scope,
            CalculationType = history.CalculationType,
            Method = history.Method,
            SafeMessage = Required(MessageSerializationSafe(safeMessage), nameof(safeMessage), 512),
            FailureCode = "risk_limit_breached",
            CorrelationId = Truncate(history.CorrelationId, 128),
            TraceId = Truncate(history.TraceId, 128),
            TraceContext = history.TraceContext,
            TraceParent = history.TraceParent,
            TraceState = history.TraceState,
            IdempotencyKey = Required(key, nameof(key), 256),
            OccurredAtUtc = now,
            CreatedAtUtc = now,
        };
    }

    public static string MessageSerializationSafe(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "Risk limit breached.";
        var trimmed = value.Trim();
        string[] sensitive = ["password", "passwd", "secret", "token", "jwt", "authorization", "connectionstring", "connection_string", "connection string", "connection-string", "apikey", "api_key"];
        if (sensitive.Any(marker => trimmed.Contains(marker, StringComparison.OrdinalIgnoreCase))) return "Sensitive details omitted.";
        return trimmed.Length <= 512 ? trimmed : trimmed[..512];
    }

    private static string Required(string value, string name, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value)) throw new DomainValidationException($"{name} is required.");
        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }

    private static string Truncate(string value, int maxLength) => value.Length <= maxLength ? value : value[..maxLength];
}

public static class RiskLimitBreachStatuses
{
    public const string Recorded = "recorded";
}
