using PortfolioRisk.Domain;
using PortfolioRisk.Domain.Identity;

namespace PortfolioRisk.Application.RiskOrchestration;

public interface IRiskCalculationRepository
{
    RiskCalculation Add(RiskCalculation calculation);

    void AddSimulationResult(PortfolioRisk.Domain.SimulationResult result);

    void AddAudit(AuditEvent auditEvent);

    Task<RiskCalculation?> FindAsync(Guid id, Guid organizationId, CancellationToken cancellationToken = default);

    Task<List<RiskCalculation>> ListAsync(Guid organizationId, CancellationToken cancellationToken = default);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
