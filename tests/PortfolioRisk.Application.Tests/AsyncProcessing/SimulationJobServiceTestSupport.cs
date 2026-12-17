using PortfolioRisk.Application.AsyncProcessing;
using PortfolioRisk.Application.PortfolioManagement;
using PortfolioRisk.Application.RiskOrchestration;
using PortfolioRisk.Domain;
using PortfolioRisk.Domain.AsyncProcessing;
using PortfolioRisk.Domain.Identity;
using NSubstitute;

namespace PortfolioRisk.Application.Tests.AsyncProcessing;

public sealed class FakeSimulationJobRepository : ISimulationJobRepository
{
    public List<SimulationJob> Jobs { get; } = [];
    public List<OutboxMessage> Outbox { get; } = [];
    public List<IdempotencyRecord> Idempotency { get; } = [];
    public List<AuditEvent> Audit { get; } = [];

    public SimulationJob Add(SimulationJob job) { Jobs.Add(job); return job; }
    public OutboxMessage AddOutboxMessage(OutboxMessage message) { Outbox.Add(message); return message; }
    public IdempotencyRecord AddIdempotencyRecord(IdempotencyRecord record) { Idempotency.Add(record); return record; }
    public void AddAudit(AuditEvent auditEvent) => Audit.Add(auditEvent);
    public Task SaveChangesAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<SimulationJob?> FindAsync(Guid simulationJobId, Guid organizationId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Jobs.FirstOrDefault(j => j.Id == simulationJobId && j.OrganizationId == organizationId));

    public Task<bool> TryClaimAsync(Guid simulationJobId, Guid organizationId, string claimedBy, TimeSpan claimExpiry, DateTimeOffset now, CancellationToken cancellationToken = default) =>
        Task.FromResult(false);

    public Task<bool> ConsumerKeyExistsAsync(Guid organizationId, string key, CancellationToken cancellationToken = default) =>
        Task.FromResult(Idempotency.Any(i => i.OrganizationId == organizationId && i.Key == key));

    public Task<SimulationJob?> FindByIdempotencyKeyAsync(Guid organizationId, Guid portfolioId, string idempotencyKey, CancellationToken cancellationToken = default) =>
        Task.FromResult(Jobs.FirstOrDefault(j => j.OrganizationId == organizationId && j.PortfolioId == portfolioId && j.IdempotencyKey == idempotencyKey));

    public Task<IdempotencyRecord?> FindIdempotencyRecordAsync(Guid organizationId, Guid portfolioId, string key, CancellationToken cancellationToken = default)
    {
        var storedKey = $"simulation.create:{organizationId:D}:{portfolioId:D}:{key}";
        return Task.FromResult(Idempotency.FirstOrDefault(i => i.OrganizationId == organizationId && i.Key == storedKey));
    }
}
