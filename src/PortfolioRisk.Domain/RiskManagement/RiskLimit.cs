using PortfolioRisk.Domain.Identity;

namespace PortfolioRisk.Domain.RiskManagement;

public sealed class RiskLimit
{
    private RiskLimit() { }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OrganizationId { get; private set; }
    public Guid? PortfolioId { get; private set; }
    public string Scope { get; private set; } = RiskLimitScopes.Portfolio;
    public string Name { get; private set; } = string.Empty;
    public string LimitType { get; private set; } = RiskLimitTypes.VaR;
    public string Metric { get; private set; } = RiskLimitMetrics.VaRDollar;
    public decimal Threshold { get; private set; }
    public string ComparisonOperator { get; private set; } = RiskLimitOperators.GreaterThan;
    public string Severity { get; private set; } = RiskLimitSeverities.Warning;
    public bool Enabled { get; private set; } = true;
    public DateTimeOffset EffectiveFromUtc { get; private set; }
    public DateTimeOffset? EffectiveToUtc { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public Guid CreatedByUserId { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }
    public uint RowVersion { get; private set; }

    public static RiskLimit Create(
        Guid organizationId,
        Guid? portfolioId,
        string scope,
        string name,
        string limitType,
        string metric,
        decimal threshold,
        string comparisonOperator,
        string severity,
        bool enabled,
        DateTimeOffset effectiveFromUtc,
        DateTimeOffset? effectiveToUtc,
        string? description,
        Guid createdByUserId,
        DateTimeOffset createdAtUtc,
        Guid? id = null)
    {
        if (organizationId == Guid.Empty) throw new DomainValidationException("OrganizationId is required.");
        if (createdByUserId == Guid.Empty) throw new DomainValidationException("CreatedByUserId is required.");
        var normalizedScope = NormalizeScope(scope);
        var normalizedType = NormalizeType(limitType);
        var normalizedMetric = NormalizeMetric(normalizedType, metric);
        var normalizedOperator = NormalizeOperator(comparisonOperator);
        var normalizedSeverity = NormalizeSeverity(severity);
        var effectiveFrom = effectiveFromUtc.ToUniversalTime();
        var effectiveTo = effectiveToUtc?.ToUniversalTime();
        Validate(normalizedScope, portfolioId, name, threshold, effectiveFrom, effectiveTo);
        var now = createdAtUtc.ToUniversalTime();
        return new RiskLimit
        {
            Id = id ?? Guid.NewGuid(),
            OrganizationId = organizationId,
            PortfolioId = normalizedScope == RiskLimitScopes.Organization ? null : portfolioId,
            Scope = normalizedScope,
            Name = Required(name, nameof(name), 128),
            LimitType = normalizedType,
            Metric = normalizedMetric,
            Threshold = threshold,
            ComparisonOperator = normalizedOperator,
            Severity = normalizedSeverity,
            Enabled = enabled,
            EffectiveFromUtc = effectiveFrom,
            EffectiveToUtc = effectiveTo,
            Description = Truncate(description?.Trim() ?? string.Empty, 512),
            CreatedByUserId = createdByUserId,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };
    }

    public void Update(
        string name,
        string limitType,
        string metric,
        decimal threshold,
        string comparisonOperator,
        string severity,
        bool enabled,
        DateTimeOffset effectiveFromUtc,
        DateTimeOffset? effectiveToUtc,
        string? description,
        DateTimeOffset updatedAtUtc,
        string scope,
        Guid? portfolioId)
    {
        var normalizedScope = NormalizeScope(scope);
        var normalizedType = NormalizeType(limitType);
        var normalizedMetric = NormalizeMetric(normalizedType, metric);
        var normalizedOperator = NormalizeOperator(comparisonOperator);
        var normalizedSeverity = NormalizeSeverity(severity);
        var effectiveFrom = effectiveFromUtc.ToUniversalTime();
        var effectiveTo = effectiveToUtc?.ToUniversalTime();
        Validate(normalizedScope, portfolioId, name, threshold, effectiveFrom, effectiveTo);
        Scope = normalizedScope;
        PortfolioId = normalizedScope == RiskLimitScopes.Organization ? null : portfolioId;
        Name = Required(name, nameof(name), 128);
        LimitType = normalizedType;
        Metric = normalizedMetric;
        Threshold = threshold;
        ComparisonOperator = normalizedOperator;
        Severity = normalizedSeverity;
        Enabled = enabled;
        EffectiveFromUtc = effectiveFrom;
        EffectiveToUtc = effectiveTo;
        Description = Truncate(description?.Trim() ?? string.Empty, 512);
        UpdatedAtUtc = updatedAtUtc.ToUniversalTime();
    }

    public bool AppliesTo(Guid organizationId, Guid? portfolioId, DateTimeOffset atUtc)
    {
        if (!Enabled || OrganizationId != organizationId) return false;
        var at = atUtc.ToUniversalTime();
        if (EffectiveFromUtc > at) return false;
        if (EffectiveToUtc.HasValue && EffectiveToUtc.Value < at) return false;
        if (Scope == RiskLimitScopes.Organization) return true;
        return PortfolioId.HasValue && PortfolioId.Value == portfolioId;
    }

    public bool IsBreached(decimal actualValue) => ComparisonOperator switch
    {
        RiskLimitOperators.GreaterThan => actualValue > Threshold,
        RiskLimitOperators.GreaterThanOrEqual => actualValue >= Threshold,
        RiskLimitOperators.LessThan => actualValue < Threshold,
        RiskLimitOperators.LessThanOrEqual => actualValue <= Threshold,
        RiskLimitOperators.Equal => actualValue == Threshold,
        RiskLimitOperators.NotEqual => actualValue != Threshold,
        _ => false,
    };

    public static string NormalizeType(string value)
    {
        var normalized = string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim().Replace("_", string.Empty).Replace("-", string.Empty);
        if (string.Equals(normalized, "Var", StringComparison.OrdinalIgnoreCase) || string.Equals(normalized, "ValueAtRisk", StringComparison.OrdinalIgnoreCase)) return RiskLimitTypes.VaR;
        if (string.Equals(normalized, "CVaR", StringComparison.OrdinalIgnoreCase) || string.Equals(normalized, "ConditionalValueAtRisk", StringComparison.OrdinalIgnoreCase)) return RiskLimitTypes.CVaR;
        foreach (var allowed in RiskLimitTypes.All)
        {
            if (string.Equals(allowed.Replace("_", string.Empty), normalized, StringComparison.OrdinalIgnoreCase)) return allowed;
        }
        throw new DomainValidationException("Unsupported risk limit type.");
    }

    public static string NormalizeOperator(string value)
    {
        var normalized = string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim();
        return normalized.ToLowerInvariant() switch
        {
            ">" or "gt" or "greaterthan" or "greater_than" => RiskLimitOperators.GreaterThan,
            ">=" or "gte" or "greaterthanorequal" or "greater_than_or_equal" => RiskLimitOperators.GreaterThanOrEqual,
            "<" or "lt" or "lessthan" or "less_than" => RiskLimitOperators.LessThan,
            "<=" or "lte" or "lessthanorequal" or "less_than_or_equal" => RiskLimitOperators.LessThanOrEqual,
            "==" or "=" or "equal" or "equals" => RiskLimitOperators.Equal,
            "!=" or "notequal" or "not_equal" or "not-equals" => RiskLimitOperators.NotEqual,
            _ when string.Equals(normalized, RiskLimitOperators.GreaterThan, StringComparison.OrdinalIgnoreCase) => RiskLimitOperators.GreaterThan,
            _ when string.Equals(normalized, RiskLimitOperators.GreaterThanOrEqual, StringComparison.OrdinalIgnoreCase) => RiskLimitOperators.GreaterThanOrEqual,
            _ when string.Equals(normalized, RiskLimitOperators.LessThan, StringComparison.OrdinalIgnoreCase) => RiskLimitOperators.LessThan,
            _ when string.Equals(normalized, RiskLimitOperators.LessThanOrEqual, StringComparison.OrdinalIgnoreCase) => RiskLimitOperators.LessThanOrEqual,
            _ when string.Equals(normalized, RiskLimitOperators.Equal, StringComparison.OrdinalIgnoreCase) => RiskLimitOperators.Equal,
            _ when string.Equals(normalized, RiskLimitOperators.NotEqual, StringComparison.OrdinalIgnoreCase) => RiskLimitOperators.NotEqual,
            _ => throw new DomainValidationException("Unsupported comparison operator."),
        };
    }

    public static string NormalizeSeverity(string value)
    {
        var normalized = string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim().ToLowerInvariant();
        return normalized switch
        {
            RiskLimitSeverities.Info => RiskLimitSeverities.Info,
            RiskLimitSeverities.Warning => RiskLimitSeverities.Warning,
            RiskLimitSeverities.Critical => RiskLimitSeverities.Critical,
            _ => throw new DomainValidationException("Unsupported risk limit severity."),
        };
    }

    public static string NormalizeScope(string value)
    {
        var normalized = string.IsNullOrWhiteSpace(value) ? RiskLimitScopes.Portfolio : value.Trim().ToLowerInvariant();
        return normalized switch
        {
            RiskLimitScopes.Organization => RiskLimitScopes.Organization,
            RiskLimitScopes.Portfolio => RiskLimitScopes.Portfolio,
            _ => throw new DomainValidationException("Unsupported risk limit scope."),
        };
    }

    private static string NormalizeMetric(string limitType, string metric)
    {
        if (string.IsNullOrWhiteSpace(metric)) return RiskLimitMetrics.DefaultFor(limitType);
        var trimmed = metric.Trim();
        return trimmed.Length <= 128 ? trimmed : trimmed[..128];
    }

    private static void Validate(string scope, Guid? portfolioId, string name, decimal threshold, DateTimeOffset effectiveFromUtc, DateTimeOffset? effectiveToUtc)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new DomainValidationException("Risk limit name is required.");
        if (name.Trim().Length > 128) throw new DomainValidationException("Risk limit name cannot exceed 128 characters.");
        // `decimal` cannot contain NaN/Infinity; transport rejects non-finite JSON. Check required value + range here.
        if (scope == RiskLimitScopes.Portfolio)
        {
            if (portfolioId is not { } id || id == Guid.Empty) throw new DomainValidationException("PortfolioId is required for portfolio-level risk limits.");
        }
        if (effectiveToUtc.HasValue && effectiveToUtc.Value < effectiveFromUtc) throw new DomainValidationException("EffectiveToUtc cannot precede EffectiveFromUtc.");
    }

    private static string Required(string value, string name, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value)) throw new DomainValidationException($"{name} is required.");
        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }

    private static string Truncate(string value, int maxLength) => value.Length <= maxLength ? value : value[..maxLength];
}

public static class RiskLimitTypes
{
    public const string VaR = "var";
    public const string CVaR = "cvar";
    public const string Volatility = "volatility";
    public const string Concentration = "concentration";
    public const string Drawdown = "drawdown";
    public const string Exposure = "exposure";
    public const string Custom = "custom";
    public static readonly IReadOnlyList<string> All = [VaR, CVaR, Volatility, Concentration, Drawdown, Exposure, Custom];
}

public static class RiskLimitMetrics
{
    public const string VaRDollar = "varDollar";
    public const string CVaRDollar = "cvarDollar";
    public const string AnnualizedVolatility = "annualizedVolatility";
    public const string MaxDrawdown = "maxDrawdown";
    public const string Concentration = "concentration";
    public const string Exposure = "exposure";
    public const string VaRPercent = "varPct";
    public const string CVaRPercent = "cvarPct";

    public static string DefaultFor(string limitType) => limitType switch
    {
        RiskLimitTypes.VaR => VaRDollar,
        RiskLimitTypes.CVaR => CVaRDollar,
        RiskLimitTypes.Volatility => AnnualizedVolatility,
        RiskLimitTypes.Concentration => Concentration,
        RiskLimitTypes.Drawdown => MaxDrawdown,
        RiskLimitTypes.Exposure => Exposure,
        _ => string.Empty,
    };
}

public static class RiskLimitOperators
{
    public const string GreaterThan = "GreaterThan";
    public const string GreaterThanOrEqual = "GreaterThanOrEqual";
    public const string LessThan = "LessThan";
    public const string LessThanOrEqual = "LessThanOrEqual";
    public const string Equal = "Equal";
    public const string NotEqual = "NotEqual";
    public static readonly IReadOnlyList<string> All = [GreaterThan, GreaterThanOrEqual, LessThan, LessThanOrEqual, Equal, NotEqual];
}

public static class RiskLimitSeverities
{
    public const string Info = "info";
    public const string Warning = "warning";
    public const string Critical = "critical";
    public static readonly IReadOnlyList<string> All = [Info, Warning, Critical];
}

public static class RiskLimitScopes
{
    public const string Organization = "organization";
    public const string Portfolio = "portfolio";
    public static readonly IReadOnlyList<string> All = [Organization, Portfolio];
}
