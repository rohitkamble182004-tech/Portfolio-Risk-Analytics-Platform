using PortfolioRisk.Domain.AsyncProcessing;
using PortfolioRisk.Domain.Identity;

namespace PortfolioRisk.Application.AsyncProcessing;

public interface ISimulationJobRepository
{
    SimulationJob Add(SimulationJob job);
    OutboxMessage AddOutboxMessage(OutboxMessage message);
    IdempotencyRecord AddIdempotencyRecord(IdempotencyRecord record);
    void AddAudit(AuditEvent auditEvent);

    Task<SimulationJob?> FindAsync(Guid simulationJobId, Guid organizationId, CancellationToken cancellationToken = default);
    Task<bool> TryClaimAsync(Guid simulationJobId, Guid organizationId, string claimedBy, TimeSpan claimExpiry, DateTimeOffset now, CancellationToken cancellationToken = default);
    Task<bool> ConsumerKeyExistsAsync(Guid organizationId, string key, CancellationToken cancellationToken = default);
    Task<SimulationJob?> FindByIdempotencyKeyAsync(Guid organizationId, Guid portfolioId, string idempotencyKey, CancellationToken cancellationToken = default);
    Task<IdempotencyRecord?> FindIdempotencyRecordAsync(Guid organizationId, Guid portfolioId, string key, CancellationToken cancellationToken = default);
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
