using PortfolioRisk.Domain.AsyncProcessing;
using PortfolioRisk.Domain.Identity;
using PortfolioRisk.Domain.RiskManagement;

namespace PortfolioRisk.Application.RiskManagement;

public interface IRiskLimitRepository
{
    RiskLimit Add(RiskLimit limit);
    void AddAudit(AuditEvent auditEvent);
    RiskLimitBreach AddBreach(RiskLimitBreach breach);
    OutboxMessage AddOutboxMessage(OutboxMessage message);

    Task<RiskLimit?> FindAsync(Guid id, Guid organizationId, Guid portfolioId, CancellationToken cancellationToken = default);
    Task<RiskLimit?> FindOrganizationLimitAsync(Guid id, Guid organizationId, CancellationToken cancellationToken = default);
    Task<List<RiskLimit>> ListForEvaluationAsync(Guid organizationId, Guid? portfolioId, DateTimeOffset atUtc, CancellationToken cancellationToken = default);
    Task<bool> BreachExistsAsync(Guid organizationId, string idempotencyKey, CancellationToken cancellationToken = default);
    Task<RiskLimitPage> SearchAsync(Guid organizationId, Guid portfolioId, bool? enabled, int page, int pageSize, string? scope = null, string? limitType = null, string? metric = null, string? severity = null, CancellationToken cancellationToken = default);
    Task<(List<RiskLimitBreach> Items, int TotalCount)> SearchBreachesAsync(Guid organizationId, Guid portfolioId, int page, int pageSize, Guid? riskLimitId = null, string? severity = null, string? limitType = null, DateTimeOffset? fromUtc = null, DateTimeOffset? toUtc = null, CancellationToken cancellationToken = default);
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
    void Remove(RiskLimit limit);
}
