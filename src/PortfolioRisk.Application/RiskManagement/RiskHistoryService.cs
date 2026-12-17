using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Application.Authorization;
using PortfolioRisk.Application.PortfolioManagement;
using PortfolioRisk.Application.RiskOrchestration;
using PortfolioRisk.Domain;
using PortfolioRisk.Domain.Identity;
using PortfolioRisk.Domain.RiskManagement;

namespace PortfolioRisk.Application.RiskManagement;

public sealed class RiskHistoryService(
    IRiskHistoryRepository repository,
    IPortfolioRepository portfolioRepository,
    IPermissionService permissionService,
    ITenantContext tenantContext,
    ICurrentUser currentUser,
    RiskMonitoringMetrics? monitoring = null)
{
    private readonly RiskMonitoringMetrics _monitoring = monitoring ?? RiskMonitoringMetrics.Shared;

    public async Task<RiskHistory?> RecordRiskCalculationAsync(RiskCalculation calculation, RiskRequestContext context, CancellationToken cancellationToken = default)
    {
        if (calculation.Status != RiskCalculationStatuses.Completed || calculation.ResultJson is null) return null;
        return await RecordCompletedAsync(calculation, context, calculation.ResultJson, null, calculation.RandomSeed, cancellationToken);
    }

    public async Task<RiskHistory?> RecordSimulationResultAsync(RiskCalculation calculation, PortfolioRisk.Domain.SimulationResult result, string resultSnapshotJson, RiskRequestContext context, CancellationToken cancellationToken = default)
    {
        if (calculation.Status != RiskCalculationStatuses.Completed) return null;
        return await RecordCompletedAsync(calculation, context, resultSnapshotJson, result.Id, result.ActualRandomSeed, cancellationToken);
    }

    public async Task<RiskHistoryPage> QueryAsync(Guid portfolioId, RiskHistoryQuery query, CancellationToken cancellationToken = default)
    {
        var (organizationId, _) = await RequirePermissionAsync(PermissionConstants.RiskCalculate, cancellationToken); // read history for risk callers
        await VerifyPortfolioOwnershipAsync(portfolioId, organizationId, cancellationToken);
        ValidateQuery(query);
        return await repository.SearchAsync(organizationId, query with { PortfolioId = portfolioId }, cancellationToken);
    }

    public async Task<RiskHistoryPage> QueryAsync(Guid portfolioId, DateTimeOffset? fromUtc, DateTimeOffset? toUtc, string? method, string? status, string? calculationType, int page, int pageSize, CancellationToken cancellationToken = default) =>
        await QueryAsync(portfolioId, new RiskHistoryQuery(portfolioId, fromUtc, toUtc, method, status, calculationType, page, pageSize), cancellationToken);

    public async Task<RiskHistoryResponse> FindAsync(Guid portfolioId, Guid riskHistoryId, CancellationToken cancellationToken = default)
    {
        var (organizationId, _) = await RequirePermissionAsync(PermissionConstants.RiskCalculate, cancellationToken);
        await VerifyPortfolioOwnershipAsync(portfolioId, organizationId, cancellationToken);
        if (riskHistoryId == Guid.Empty) throw new RiskNotFoundException("Risk history record not found.");
        var history = await repository.FindAsync(riskHistoryId, organizationId, portfolioId, cancellationToken)
            ?? throw new RiskNotFoundException("Risk history record not found.");
        if (history.OrganizationId != organizationId || history.PortfolioId != portfolioId) throw new RiskForbiddenException(errorCode: "cross_tenant_denied");
        return RiskHistoryMapping.ToResponse(history);
    }

    private async Task<RiskHistory?> RecordCompletedAsync(RiskCalculation calculation, RiskRequestContext context, string resultSnapshotJson, Guid? sourceSimulationResultId, int? actualRandomSeed, CancellationToken cancellationToken)
    {
        if (await repository.ExistsAsync(calculation.OrganizationId, calculation.Id, calculation.CalculationType, cancellationToken)) return null;

        var history = RiskHistory.Create(
            calculation.OrganizationId,
            calculation.PortfolioId,
            calculation.InitiatingUserId,
            calculation.RequestId,
            calculation.Id,
            sourceSimulationResultId,
            calculation.CalculationType,
            calculation.Method,
            calculation.InputSnapshotJson,
            calculation.InputSnapshotHash,
            resultSnapshotJson,
            calculation.CalculationVersion,
            calculation.EngineVersion,
            calculation.SimulationModel,
            calculation.MarketDataSource,
            calculation.MarketDataAsOfReference,
            calculation.MarketDataIsSynthetic,
            calculation.RandomSeed,
            actualRandomSeed,
            calculation.DurationMs,
            ReadStrings(calculation.WarningsJson),
            ReadStrings(calculation.ValidationErrorsJson),
            calculation.CorrelationId,
            calculation.TraceId,
            context.TraceContext ?? MessageTraceContext(context),
            context.TraceParent,
            context.TraceState,
            calculation.CreatedAtUtc,
            calculation.CompletedAtUtc ?? DateTimeOffset.UtcNow);

        repository.Add(history);
        repository.AddAudit(new AuditEvent(
            "risk.history.recorded",
            nameof(RiskHistory),
            history.Id.ToString(),
            calculation.OrganizationId,
            calculation.InitiatingUserId,
            CorrelationId: calculation.CorrelationId,
            TraceId: calculation.TraceId,
            PayloadJson: "{\"calculationType\":\"" + calculation.CalculationType + "\",\"status\":\"completed\"}",
            OccurredAtUtc: history.CompletedAtUtc));
        await repository.SaveChangesAsync(cancellationToken);
        _monitoring.RiskHistoryRecorded(history.CalculationType, history.Method);
        return history;
    }

    private static string MessageTraceContext(RiskRequestContext context) => System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, object?> { ["correlationId"] = context.CorrelationId, ["traceId"] = context.TraceId });

    private async Task<(Guid OrganizationId, Guid ActorUserId)> RequirePermissionAsync(string permission, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated) throw new RiskForbiddenException(errorCode: "unauthenticated");
        if (currentUser.UserId is not { } actorUserId || actorUserId == Guid.Empty) throw new RiskForbiddenException(errorCode: "missing_user");
        if (tenantContext.OrganizationId is not { } organizationId || organizationId == Guid.Empty) throw new RiskForbiddenException(errorCode: "missing_tenant");
        if (!await permissionService.IsActiveMemberAsync(actorUserId, organizationId, cancellationToken)) throw new RiskForbiddenException(errorCode: "membership_denied");
        if (!await permissionService.HasPermissionAsync(actorUserId, organizationId, permission, cancellationToken)) throw new RiskForbiddenException(errorCode: "permission_denied");
        return (organizationId, actorUserId);
    }

    private async Task VerifyPortfolioOwnershipAsync(Guid portfolioId, Guid organizationId, CancellationToken cancellationToken)
    {
        if (portfolioId == Guid.Empty) throw new RiskNotFoundException();
        var portfolio = await portfolioRepository.FindAsync(portfolioId, organizationId, cancellationToken) ?? throw new RiskNotFoundException();
        if (portfolio.OrganizationId != organizationId) throw new RiskForbiddenException(errorCode: "cross_tenant_denied");
    }

    private static void ValidateQuery(RiskHistoryQuery query)
    {
        if (query.Page < 1 || query.Page > 1_000_000 || query.PageSize < 1 || query.PageSize > 200) throw new RiskValidationException("page must be >= 1 and pageSize must be between 1 and 200.");
        if (query.FromUtc.HasValue && query.ToUtc.HasValue && query.FromUtc.Value > query.ToUtc.Value) throw new RiskValidationException("from must be earlier than to.");
        if (query.Method is { Length: > 64 }) throw new RiskValidationException("method filter is too long.");
        if (query.Status is { Length: > 32 }) throw new RiskValidationException("status filter is too long.");
        if (query.CalculationType is { Length: > 64 }) throw new RiskValidationException("calculationType filter is too long.");
        if (!string.Equals(query.SortDirection, "asc", StringComparison.OrdinalIgnoreCase) && !string.Equals(query.SortDirection, "desc", StringComparison.OrdinalIgnoreCase)) throw new RiskValidationException("sortDirection must be asc or desc.");
    }

    private static List<string> ReadStrings(string json)
    {
        try { return System.Text.Json.JsonSerializer.Deserialize<List<string>>(json) ?? []; }
        catch (System.Text.Json.JsonException) { return []; }
    }
}
