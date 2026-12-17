using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Application.Authorization;
using PortfolioRisk.Application.PortfolioManagement;
using PortfolioRisk.Application.RiskOrchestration;
using PortfolioRisk.Domain.Identity;
using PortfolioRisk.Domain.RiskManagement;

namespace PortfolioRisk.Application.RiskManagement;

public sealed class RiskLimitService(
    IRiskLimitRepository repository,
    IPortfolioRepository portfolioRepository,
    IPermissionService permissionService,
    ITenantContext tenantContext,
    ICurrentUser currentUser)
{
    public async Task<RiskLimitResponse> CreateAsync(Guid portfolioId, CreateRiskLimitCommand command, RiskRequestContext? requestContext = null, CancellationToken cancellationToken = default)
    {
        var (organizationId, actorUserId) = await RequirePermissionAsync(PermissionConstants.RiskLimitsManage, cancellationToken);
        await VerifyPortfolioOwnershipAsync(portfolioId, organizationId, cancellationToken);
        RiskLimit limit;
        try
        {
            var scope = RiskLimit.NormalizeScope(command.Scope);
            Guid? scopedPortfolioId = scope == RiskLimitScopes.Organization ? null : (Guid?)portfolioId;
            limit = RiskLimit.Create(
                organizationId,
                scopedPortfolioId,
                scope,
                command.Name,
                command.LimitType,
                command.Metric,
                command.Threshold,
                command.ComparisonOperator,
                command.Severity,
                command.Enabled,
                command.EffectiveFromUtc,
                command.EffectiveToUtc,
                command.Description,
                actorUserId,
                DateTimeOffset.UtcNow);
        }
        catch (DomainValidationException exception)
        {
            throw new RiskValidationException(exception.Message, [exception.Message]);
        }

        repository.Add(limit);
        repository.AddAudit(new AuditEvent(
            "risk.limit.created",
            nameof(RiskLimit),
            limit.Id.ToString(),
            organizationId,
            actorUserId,
            CorrelationId: requestContext?.CorrelationId,
            TraceId: requestContext?.TraceId,
            PayloadJson: "{\"limitType\":\"" + limit.LimitType + "\",\"severity\":\"" + limit.Severity + "\",\"scope\":\"" + limit.Scope + "\"}"));
        await repository.SaveChangesAsync(cancellationToken);
        return RiskLimitMapping.ToResponse(limit);
    }

    public async Task<RiskLimitResponse> UpdateAsync(Guid portfolioId, Guid riskLimitId, UpdateRiskLimitCommand command, RiskRequestContext? requestContext = null, CancellationToken cancellationToken = default)
    {
        var (organizationId, actorUserId) = await RequirePermissionAsync(PermissionConstants.RiskLimitsManage, cancellationToken);
        await VerifyPortfolioOwnershipAsync(portfolioId, organizationId, cancellationToken);
        var limit = await FindLimitAsync(riskLimitId, organizationId, portfolioId, cancellationToken);
        try
        {
            var scope = RiskLimit.NormalizeScope(command.Scope);
            Guid? scopedPortfolioId = scope == RiskLimitScopes.Organization ? null : (Guid?)portfolioId;
            limit.Update(
                command.Name,
                command.LimitType,
                command.Metric,
                command.Threshold,
                command.ComparisonOperator,
                command.Severity,
                command.Enabled,
                command.EffectiveFromUtc,
                command.EffectiveToUtc,
                command.Description,
                DateTimeOffset.UtcNow,
                scope,
                scopedPortfolioId);
        }
        catch (DomainValidationException exception)
        {
            throw new RiskValidationException(exception.Message, [exception.Message]);
        }

        repository.AddAudit(new AuditEvent(
            "risk.limit.updated",
            nameof(RiskLimit),
            limit.Id.ToString(),
            organizationId,
            actorUserId,
            CorrelationId: requestContext?.CorrelationId,
            TraceId: requestContext?.TraceId,
            PayloadJson: "{\"enabled\":\"" + limit.Enabled.ToString(System.Globalization.CultureInfo.InvariantCulture).ToLowerInvariant() + "\"}"));
        await repository.SaveChangesAsync(cancellationToken);
        return RiskLimitMapping.ToResponse(limit);
    }

    public async Task DeleteAsync(Guid portfolioId, Guid riskLimitId, RiskRequestContext? requestContext = null, CancellationToken cancellationToken = default)
    {
        var (organizationId, actorUserId) = await RequirePermissionAsync(PermissionConstants.RiskLimitsManage, cancellationToken);
        await VerifyPortfolioOwnershipAsync(portfolioId, organizationId, cancellationToken);
        var limit = await FindLimitAsync(riskLimitId, organizationId, portfolioId, cancellationToken);
        repository.Remove(limit);
        repository.AddAudit(new AuditEvent(
            "risk.limit.deleted",
            nameof(RiskLimit),
            limit.Id.ToString(),
            organizationId,
            actorUserId,
            CorrelationId: requestContext?.CorrelationId,
            TraceId: requestContext?.TraceId,
            PayloadJson: "{}"));
        await repository.SaveChangesAsync(cancellationToken);
    }

    public async Task<RiskLimitPage> ListAsync(Guid portfolioId, bool? enabled, int page, int pageSize, string? scope = null, string? limitType = null, string? metric = null, string? severity = null, CancellationToken cancellationToken = default)
    {
        var (organizationId, _) = await RequirePermissionAsync(PermissionConstants.RiskLimitsRead, cancellationToken);
        await VerifyPortfolioOwnershipAsync(portfolioId, organizationId, cancellationToken);
        page = Math.Clamp(page < 1 ? 1 : page, 1, 1_000_000); pageSize = Math.Clamp(pageSize, 1, 200); // safe pagination
        string? normalizedScope; string? normalizedType; string? normalizedMetric; string? normalizedSeverity;
        try
        {
            normalizedScope = string.IsNullOrWhiteSpace(scope) ? null : RiskLimit.NormalizeScope(scope);
            normalizedType = string.IsNullOrWhiteSpace(limitType) ? null : RiskLimit.NormalizeType(limitType);
            normalizedSeverity = string.IsNullOrWhiteSpace(severity) ? null : RiskLimit.NormalizeSeverity(severity);
            if (metric is { Length: > 128 }) throw new DomainValidationException("metric filter is too long.");
            normalizedMetric = string.IsNullOrWhiteSpace(metric) ? null : metric.Trim();
        }
        catch (DomainValidationException exception) { throw new RiskValidationException(exception.Message, [exception.Message]); }
        return await repository.SearchAsync(organizationId, portfolioId, enabled, page, pageSize, normalizedScope, normalizedType, normalizedMetric, normalizedSeverity, cancellationToken);
    }

    public async Task<RiskLimitResponse> FindAsync(Guid portfolioId, Guid riskLimitId, CancellationToken cancellationToken = default)
    {
        var (organizationId, _) = await RequirePermissionAsync(PermissionConstants.RiskLimitsRead, cancellationToken);
        await VerifyPortfolioOwnershipAsync(portfolioId, organizationId, cancellationToken);
        var limit = await FindLimitAsync(riskLimitId, organizationId, portfolioId, cancellationToken);
        return RiskLimitMapping.ToResponse(limit);
    }

    public async Task<(List<RiskLimitBreachResponse> Items, int TotalCount, int Page, int PageSize)> ListBreachesAsync(Guid portfolioId, int page, int pageSize, Guid? riskLimitId = null, string? severity = null, string? limitType = null, DateTimeOffset? fromUtc = null, DateTimeOffset? toUtc = null, CancellationToken cancellationToken = default)
    {
        var (organizationId, _) = await RequirePermissionAsync(PermissionConstants.RiskLimitsRead, cancellationToken);
        await VerifyPortfolioOwnershipAsync(portfolioId, organizationId, cancellationToken);
        page = Math.Clamp(page < 1 ? 1 : page, 1, 1_000_000); pageSize = Math.Clamp(pageSize, 1, 200); // safe pagination
        string? normalizedSeverity; string? normalizedType;
        try
        {
            normalizedSeverity = string.IsNullOrWhiteSpace(severity) ? null : RiskLimit.NormalizeSeverity(severity);
            normalizedType = string.IsNullOrWhiteSpace(limitType) ? null : RiskLimit.NormalizeType(limitType);
        }
        catch (DomainValidationException exception) { throw new RiskValidationException(exception.Message, [exception.Message]); }
        if (riskLimitId == Guid.Empty) throw new RiskValidationException("riskLimitId filter cannot be empty.");
        if (fromUtc.HasValue && toUtc.HasValue && fromUtc.Value.ToUniversalTime() > toUtc.Value.ToUniversalTime()) throw new RiskValidationException("from must be earlier than to.");
        var (items, total) = await repository.SearchBreachesAsync(organizationId, portfolioId, page, pageSize, riskLimitId, normalizedSeverity, normalizedType, fromUtc?.ToUniversalTime(), toUtc?.ToUniversalTime(), cancellationToken);
        return (items.Select(RiskLimitMapping.ToResponse).ToList(), total, page, pageSize);
    }

    private async Task<RiskLimit> FindLimitAsync(Guid id, Guid organizationId, Guid portfolioId, CancellationToken cancellationToken)
    {
        if (id == Guid.Empty) throw new RiskNotFoundException("Risk limit not found.");
        // Limits can be portfolio-level for this portfolio or organization-level for this organization.
        var portfolioLimit = await repository.FindAsync(id, organizationId, portfolioId, cancellationToken);
        if (portfolioLimit is not null) return portfolioLimit;
        var organizationLimit = await repository.FindOrganizationLimitAsync(id, organizationId, cancellationToken);
        if (organizationLimit is not null) return organizationLimit;
        throw new RiskNotFoundException("Risk limit not found.");
    }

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
}
