using Microsoft.EntityFrameworkCore;
using PortfolioRisk.Application.RiskOrchestration;
using PortfolioRisk.Domain;
using PortfolioRisk.Domain.Identity;
using PortfolioRisk.Infrastructure.Persistence;

namespace PortfolioRisk.Infrastructure.RiskOrchestration;

public sealed class EfCoreRiskCalculationRepository(PortfolioRiskDbContext dbContext) : IRiskCalculationRepository
{
    public RiskCalculation Add(RiskCalculation calculation) => dbContext.RiskCalculations.Add(calculation).Entity;

    public void AddSimulationResult(PortfolioRisk.Domain.SimulationResult result) => dbContext.SimulationResults.Add(result);

    public void AddAudit(AuditEvent auditEvent) => dbContext.AuditLogs.Add(AuditLog.Create(EfCoreAuditStore.Sanitize(auditEvent)));

    public Task<RiskCalculation?> FindAsync(Guid id, Guid organizationId, CancellationToken cancellationToken = default) =>
        dbContext.RiskCalculations.FirstOrDefaultAsync(r => r.Id == id && r.OrganizationId == organizationId, cancellationToken);

    public Task<List<RiskCalculation>> ListAsync(Guid organizationId, CancellationToken cancellationToken = default) =>
        dbContext.RiskCalculations.Where(r => r.OrganizationId == organizationId).OrderByDescending(r => r.CreatedAtUtc).ToListAsync(cancellationToken);

    public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception is DbUpdateConcurrencyException)
        {
            throw new RiskCalculationFailedException("Risk calculation persistence conflict.", "persistence_conflict");
        }
    }
}
