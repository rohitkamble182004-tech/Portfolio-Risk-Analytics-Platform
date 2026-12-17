using Microsoft.EntityFrameworkCore;
using PortfolioRisk.Application.RiskManagement;
using PortfolioRisk.Domain.AsyncProcessing;
using PortfolioRisk.Domain.Identity;
using PortfolioRisk.Domain.RiskManagement;
using PortfolioRisk.Infrastructure.Persistence;

namespace PortfolioRisk.Infrastructure.RiskManagement;

public sealed class EfCoreRiskLimitRepository(PortfolioRiskDbContext dbContext) : IRiskLimitRepository
{
    public RiskLimit Add(RiskLimit limit) => dbContext.RiskLimits.Add(limit).Entity;
    public void AddAudit(AuditEvent auditEvent) => dbContext.AuditLogs.Add(AuditLog.Create(EfCoreAuditStore.Sanitize(auditEvent)));
    public RiskLimitBreach AddBreach(RiskLimitBreach breach) => dbContext.RiskLimitBreaches.Add(breach).Entity;
    public OutboxMessage AddOutboxMessage(OutboxMessage message) => dbContext.OutboxMessages.Add(message).Entity;

    public Task<RiskLimit?> FindAsync(Guid id, Guid organizationId, Guid portfolioId, CancellationToken cancellationToken = default) =>
        dbContext.RiskLimits.FirstOrDefaultAsync(l => l.Id == id && l.OrganizationId == organizationId && l.PortfolioId == portfolioId, cancellationToken);

    public Task<RiskLimit?> FindOrganizationLimitAsync(Guid id, Guid organizationId, CancellationToken cancellationToken = default) =>
        dbContext.RiskLimits.FirstOrDefaultAsync(l => l.Id == id && l.OrganizationId == organizationId && l.PortfolioId == null, cancellationToken);

    public Task<List<RiskLimit>> ListForEvaluationAsync(Guid organizationId, Guid? portfolioId, DateTimeOffset atUtc, CancellationToken cancellationToken = default) =>
        dbContext.RiskLimits.Where(l => l.OrganizationId == organizationId && l.Enabled &&
                (l.PortfolioId == null || l.PortfolioId == portfolioId) &&
                l.EffectiveFromUtc <= atUtc && (l.EffectiveToUtc == null || l.EffectiveToUtc >= atUtc))
            .ToListAsync(cancellationToken);

    public Task<bool> BreachExistsAsync(Guid organizationId, string idempotencyKey, CancellationToken cancellationToken = default) =>
        dbContext.RiskLimitBreaches.AnyAsync(b => b.OrganizationId == organizationId && b.IdempotencyKey == idempotencyKey, cancellationToken);

    public async Task<RiskLimitPage> SearchAsync(Guid organizationId, Guid portfolioId, bool? enabled, int page, int pageSize, string? scope = null, string? limitType = null, string? metric = null, string? severity = null, CancellationToken cancellationToken = default)
    {
        page = Math.Clamp(page < 1 ? 1 : page, 1, 1_000_000); pageSize = Math.Clamp(pageSize, 1, 200);
        var filtered = dbContext.RiskLimits.Where(l => l.OrganizationId == organizationId && (l.PortfolioId == portfolioId || l.PortfolioId == null));
        if (enabled.HasValue) filtered = filtered.Where(l => l.Enabled == enabled.Value);
        if (!string.IsNullOrWhiteSpace(scope)) { var value = scope; filtered = filtered.Where(l => l.Scope == value); }
        if (!string.IsNullOrWhiteSpace(limitType)) { var value = limitType; filtered = filtered.Where(l => l.LimitType == value); }
        if (!string.IsNullOrWhiteSpace(metric)) { var value = metric; filtered = filtered.Where(l => l.Metric == value); }
        if (!string.IsNullOrWhiteSpace(severity)) { var value = severity; filtered = filtered.Where(l => l.Severity == value); }
        var total = await filtered.CountAsync(cancellationToken);
        var skip = (int)Math.Min(int.MaxValue, ((long)page - 1) * pageSize); // no overflow on huge safe pages; `Skip` remains bounded by requested page
        var items = await filtered.OrderBy(l => l.Name).Skip(skip).Take(pageSize).ToListAsync(cancellationToken);
        return new RiskLimitPage(items.Select(RiskLimitMapping.ToResponse).ToList(), page, pageSize, total, (int)Math.Ceiling(total / (double)pageSize));
    }

    public async Task<(List<RiskLimitBreach> Items, int TotalCount)> SearchBreachesAsync(Guid organizationId, Guid portfolioId, int page, int pageSize, Guid? riskLimitId = null, string? severity = null, string? limitType = null, DateTimeOffset? fromUtc = null, DateTimeOffset? toUtc = null, CancellationToken cancellationToken = default)
    {
        page = Math.Clamp(page < 1 ? 1 : page, 1, 1_000_000); pageSize = Math.Clamp(pageSize, 1, 200);
        var filtered = dbContext.RiskLimitBreaches.Where(b => b.OrganizationId == organizationId && b.PortfolioId == portfolioId);
        if (riskLimitId.HasValue) filtered = filtered.Where(b => b.RiskLimitId == riskLimitId.Value);
        if (!string.IsNullOrWhiteSpace(severity)) { var value = severity; filtered = filtered.Where(b => b.Severity == value); }
        if (!string.IsNullOrWhiteSpace(limitType)) { var value = limitType; filtered = filtered.Where(b => b.LimitType == value); }
        if (fromUtc.HasValue) filtered = filtered.Where(b => b.OccurredAtUtc >= fromUtc.Value.ToUniversalTime());
        if (toUtc.HasValue) filtered = filtered.Where(b => b.OccurredAtUtc <= toUtc.Value.ToUniversalTime());
        var total = await filtered.CountAsync(cancellationToken);
        var skip = (int)Math.Min(int.MaxValue, ((long)page - 1) * pageSize);
        var items = await filtered.OrderByDescending(b => b.OccurredAtUtc).Skip(skip).Take(pageSize).ToListAsync(cancellationToken);
        return (items, total);
    }

    public void Remove(RiskLimit limit) => dbContext.RiskLimits.Remove(limit);
    public Task SaveChangesAsync(CancellationToken cancellationToken = default) => dbContext.SaveChangesAsync(cancellationToken);
}
