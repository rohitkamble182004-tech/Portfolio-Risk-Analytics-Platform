using PortfolioRisk.Domain.RiskManagement;

namespace PortfolioRisk.Application.RiskManagement;

public sealed record CreateRiskLimitCommand(
    string Name,
    string Scope,
    string LimitType,
    string Metric,
    decimal Threshold,
    string ComparisonOperator,
    string Severity,
    bool Enabled,
    DateTimeOffset EffectiveFromUtc,
    DateTimeOffset? EffectiveToUtc,
    string? Description);

public sealed record UpdateRiskLimitCommand(
    string Name,
    string Scope,
    string LimitType,
    string Metric,
    decimal Threshold,
    string ComparisonOperator,
    string Severity,
    bool Enabled,
    DateTimeOffset EffectiveFromUtc,
    DateTimeOffset? EffectiveToUtc,
    string? Description);

public sealed record RiskLimitResponse(
    Guid RiskLimitId,
    Guid OrganizationId,
    Guid? PortfolioId,
    string Scope,
    string Name,
    string LimitType,
    string Metric,
    decimal Threshold,
    string ComparisonOperator,
    string Severity,
    bool Enabled,
    DateTimeOffset EffectiveFromUtc,
    DateTimeOffset? EffectiveToUtc,
    string Description,
    Guid CreatedByUserId,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public sealed record RiskLimitPage(
    List<RiskLimitResponse> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages);

public sealed record RiskLimitBreachResponse(
    Guid BreachId,
    Guid OrganizationId,
    Guid PortfolioId,
    Guid RiskLimitId,
    Guid RiskHistoryId,
    Guid SourceRiskCalculationId,
    Guid RequestId,
    Guid InitiatingUserId,
    string LimitName,
    string LimitType,
    string Metric,
    decimal ActualValue,
    decimal Threshold,
    string ComparisonOperator,
    string Severity,
    string Scope,
    string CalculationType,
    string Method,
    string SafeMessage,
    string FailureCode,
    string CorrelationId,
    string TraceId,
    string TraceContext,
    string? TraceParent,
    string? TraceState,
    string IdempotencyKey,
    DateTimeOffset OccurredAtUtc,
    DateTimeOffset CreatedAtUtc);

public static class RiskLimitMapping
{
    public static RiskLimitResponse ToResponse(RiskLimit limit) => new(
        limit.Id,
        limit.OrganizationId,
        limit.PortfolioId,
        limit.Scope,
        limit.Name,
        limit.LimitType,
        limit.Metric,
        limit.Threshold,
        limit.ComparisonOperator,
        limit.Severity,
        limit.Enabled,
        limit.EffectiveFromUtc,
        limit.EffectiveToUtc,
        limit.Description,
        limit.CreatedByUserId,
        limit.CreatedAtUtc,
        limit.UpdatedAtUtc);

    public static RiskLimitBreachResponse ToResponse(RiskLimitBreach breach) => new(
        breach.Id,
        breach.OrganizationId,
        breach.PortfolioId,
        breach.RiskLimitId,
        breach.RiskHistoryId,
        breach.SourceRiskCalculationId,
        breach.RequestId,
        breach.InitiatingUserId,
        breach.LimitName,
        breach.LimitType,
        breach.Metric,
        breach.ActualValue,
        breach.Threshold,
        breach.ComparisonOperator,
        breach.Severity,
        breach.Scope,
        breach.CalculationType,
        breach.Method,
        breach.SafeMessage,
        breach.FailureCode,
        breach.CorrelationId,
        breach.TraceId,
        breach.TraceContext,
        breach.TraceParent,
        breach.TraceState,
        breach.IdempotencyKey,
        breach.OccurredAtUtc,
        breach.CreatedAtUtc);
}
