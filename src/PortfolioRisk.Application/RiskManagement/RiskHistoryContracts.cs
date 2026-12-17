using PortfolioRisk.Domain.RiskManagement;

namespace PortfolioRisk.Application.RiskManagement;

public sealed record RiskHistoryQuery(
    Guid PortfolioId,
    DateTimeOffset? FromUtc = null,
    DateTimeOffset? ToUtc = null,
    string? Method = null,
    string? Status = null,
    string? CalculationType = null,
    int Page = 1,
    int PageSize = 50,
    string SortBy = "createdAtUtc",
    string SortDirection = "desc");

public sealed record RiskHistoryPage(
    List<RiskHistoryResponse> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages);

public sealed record RiskHistoryResponse(
    Guid RiskHistoryId,
    Guid OrganizationId,
    Guid? PortfolioId,
    Guid InitiatingUserId,
    Guid RequestId,
    Guid SourceRiskCalculationId,
    Guid? SourceSimulationResultId,
    string CalculationType,
    string Method,
    string Status,
    string RequestSnapshot,
    string RequestSnapshotHash,
    string ResultSnapshot,
    string CalculationVersion,
    string EngineVersion,
    string SimulationModel,
    string MarketDataSource,
    string MarketDataAsOfReference,
    bool MarketDataIsSynthetic,
    int? RandomSeed,
    int? ActualRandomSeed,
    int DurationMs,
    List<string> Warnings,
    List<string> ValidationErrors,
    string CorrelationId,
    string TraceId,
    string TraceContext,
    string? TraceParent,
    string? TraceState,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset CompletedAtUtc);

public static class RiskHistoryMapping
{
    public static RiskHistoryResponse ToResponse(RiskHistory history) => new(
        history.Id,
        history.OrganizationId,
        history.PortfolioId,
        history.InitiatingUserId,
        history.RequestId,
        history.SourceRiskCalculationId,
        history.SourceSimulationResultId,
        history.CalculationType,
        history.Method,
        history.Status,
        history.RequestSnapshotJson,
        history.RequestSnapshotHash,
        history.ResultSnapshotJson,
        history.CalculationVersion,
        history.EngineVersion,
        history.SimulationModel,
        history.MarketDataSource,
        history.MarketDataAsOfReference,
        history.MarketDataIsSynthetic,
        history.RandomSeed,
        history.ActualRandomSeed,
        history.DurationMs,
        ReadStrings(history.WarningsJson),
        ReadStrings(history.ValidationErrorsJson),
        history.CorrelationId,
        history.TraceId,
        history.TraceContext,
        history.TraceParent,
        history.TraceState,
        history.CreatedAtUtc,
        history.CompletedAtUtc);

    public static List<string> ReadStrings(string json)
    {
        try { return System.Text.Json.JsonSerializer.Deserialize<List<string>>(json) ?? []; }
        catch (System.Text.Json.JsonException) { return []; }
    }
}
