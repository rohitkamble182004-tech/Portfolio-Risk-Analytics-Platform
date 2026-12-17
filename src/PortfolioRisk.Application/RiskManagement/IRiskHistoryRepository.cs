using PortfolioRisk.Domain.Identity;
using PortfolioRisk.Domain.RiskManagement;

namespace PortfolioRisk.Application.RiskManagement;

public interface IRiskHistoryRepository
{
    RiskHistory Add(RiskHistory history);
    void AddAudit(AuditEvent auditEvent);

    Task<RiskHistory?> FindAsync(Guid id, Guid organizationId, Guid portfolioId, CancellationToken cancellationToken = default);
    Task<bool> ExistsAsync(Guid organizationId, Guid sourceRiskCalculationId, string calculationType, CancellationToken cancellationToken = default);
    Task<RiskHistoryPage> SearchAsync(Guid organizationId, RiskHistoryQuery query, CancellationToken cancellationToken = default);
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
