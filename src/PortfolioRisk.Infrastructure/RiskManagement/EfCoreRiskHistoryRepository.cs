using Microsoft.EntityFrameworkCore;
using PortfolioRisk.Application.RiskManagement;
using PortfolioRisk.Domain.Identity;
using PortfolioRisk.Domain.RiskManagement;
using PortfolioRisk.Infrastructure.Persistence;

namespace PortfolioRisk.Infrastructure.RiskManagement;

public sealed class EfCoreRiskHistoryRepository(PortfolioRiskDbContext dbContext) : IRiskHistoryRepository
{
    public RiskHistory Add(RiskHistory history) => dbContext.RiskHistory.Add(history).Entity;

    public void AddAudit(AuditEvent auditEvent) => dbContext.AuditLogs.Add(AuditLog.Create(EfCoreAuditStore.Sanitize(auditEvent)));

    public Task<RiskHistory?> FindAsync(Guid id, Guid organizationId, Guid portfolioId, CancellationToken cancellationToken = default) =>
        dbContext.RiskHistory.FirstOrDefaultAsync(h => h.Id == id && h.OrganizationId == organizationId && h.PortfolioId == portfolioId, cancellationToken);

    public Task<bool> ExistsAsync(Guid organizationId, Guid sourceRiskCalculationId, string calculationType, CancellationToken cancellationToken = default) =>
        dbContext.RiskHistory.AnyAsync(h => h.OrganizationId == organizationId && h.SourceRiskCalculationId == sourceRiskCalculationId && h.CalculationType == calculationType, cancellationToken);

    public async Task<RiskHistoryPage> SearchAsync(Guid organizationId, RiskHistoryQuery query, CancellationToken cancellationToken = default)
    {
        var page = Math.Max(1, query.Page); var pageSize = Math.Clamp(query.PageSize, 1, 200);
        var filtered = dbContext.RiskHistory.Where(h => h.OrganizationId == organizationId && h.PortfolioId == query.PortfolioId);
        if (query.FromUtc.HasValue) filtered = filtered.Where(h => h.CompletedAtUtc >= query.FromUtc.Value.ToUniversalTime());
        if (query.ToUtc.HasValue) filtered = filtered.Where(h => h.CompletedAtUtc <= query.ToUtc.Value.ToUniversalTime());
        if (!string.IsNullOrWhiteSpace(query.Method)) { var method = query.Method.Trim(); filtered = filtered.Where(h => h.Method == method); }
        if (!string.IsNullOrWhiteSpace(query.Status)) { var status = query.Status.Trim(); filtered = filtered.Where(h => h.Status == status); }
        if (!string.IsNullOrWhiteSpace(query.CalculationType)) { var calculationType = query.CalculationType.Trim(); filtered = filtered.Where(h => h.CalculationType == calculationType); }

        var total = await filtered.CountAsync(cancellationToken);
        var descending = string.Equals(query.SortDirection, "desc", StringComparison.OrdinalIgnoreCase);
        var ordered = (query.SortBy ?? "createdAtUtc").ToLowerInvariant() switch
        {
            "completed" or "completedat" or "completedatutc" => descending ? filtered.OrderByDescending(h => h.CompletedAtUtc) : filtered.OrderBy(h => h.CompletedAtUtc),
            "method" => descending ? filtered.OrderByDescending(h => h.Method) : filtered.OrderBy(h => h.Method),
            "calculationtype" => descending ? filtered.OrderByDescending(h => h.CalculationType) : filtered.OrderBy(h => h.CalculationType),
            "status" => descending ? filtered.OrderByDescending(h => h.Status) : filtered.OrderBy(h => h.Status),
            "created" or "createdat" or "createdatutc" => descending ? filtered.OrderByDescending(h => h.CreatedAtUtc) : filtered.OrderBy(h => h.CreatedAtUtc),
            _ => descending ? filtered.OrderByDescending(h => h.CreatedAtUtc) : filtered.OrderBy(h => h.CreatedAtUtc),
        };
        var items = await ordered.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        return new RiskHistoryPage(items.Select(RiskHistoryMapping.ToResponse).ToList(), page, pageSize, total, (int)Math.Ceiling(total / (double)pageSize));
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) => dbContext.SaveChangesAsync(cancellationToken);
}
