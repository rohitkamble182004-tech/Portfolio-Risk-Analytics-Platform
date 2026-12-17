using Microsoft.EntityFrameworkCore;
using PortfolioRisk.Application.AsyncProcessing;
using PortfolioRisk.Domain.AsyncProcessing;
using PortfolioRisk.Domain.Identity;
using PortfolioRisk.Infrastructure.Persistence;

namespace PortfolioRisk.Infrastructure.AsyncProcessing;

public sealed class EfCoreSimulationJobRepository(PortfolioRiskDbContext dbContext) : ISimulationJobRepository
{
    public SimulationJob Add(SimulationJob job) => dbContext.SimulationJobs.Add(job).Entity;
    public OutboxMessage AddOutboxMessage(OutboxMessage message) => dbContext.OutboxMessages.Add(message).Entity;
    public IdempotencyRecord AddIdempotencyRecord(IdempotencyRecord record) => dbContext.IdempotencyRecords.Add(record).Entity;
    public void AddAudit(AuditEvent auditEvent) => dbContext.AuditLogs.Add(AuditLog.Create(EfCoreAuditStore.Sanitize(auditEvent)));

    public async Task<SimulationJob?> FindAsync(Guid simulationJobId, Guid organizationId, CancellationToken cancellationToken = default)
    {
        var job = await dbContext.SimulationJobs.FirstOrDefaultAsync(j => j.Id == simulationJobId && j.OrganizationId == organizationId, cancellationToken);
        if (job is not null) await dbContext.Entry(job).ReloadAsync(cancellationToken);
        return job;
    }

    public async Task<bool> TryClaimAsync(Guid simulationJobId, Guid organizationId, string claimedBy, TimeSpan claimExpiry, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var claimToken = Guid.NewGuid();
        var safeClaimedBy = string.IsNullOrWhiteSpace(claimedBy) ? "worker" : claimedBy.Trim()[..Math.Min(claimedBy.Trim().Length, 128)];
        var staleCutoff = now.ToUniversalTime() - (claimExpiry <= TimeSpan.Zero ? TimeSpan.FromSeconds(30) : claimExpiry);
        var claimedAt = now.ToUniversalTime();

        var updated = await dbContext.SimulationJobs.IgnoreQueryFilters()
            .Where(j => j.Id == simulationJobId && j.OrganizationId == organizationId &&
                (j.Status == SimulationJobStatuses.Queued || j.Status == SimulationJobStatuses.Retrying ||
                 (j.Status == SimulationJobStatuses.Processing && j.ClaimedAtUtc != null && j.ClaimedAtUtc < staleCutoff)))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(j => j.Status, SimulationJobStatuses.Processing)
                .SetProperty(j => j.ClaimToken, claimToken)
                .SetProperty(j => j.ClaimedAtUtc, claimedAt)
                .SetProperty(j => j.ClaimedBy, safeClaimedBy)
                .SetProperty(j => j.StartedAtUtc, j => j.StartedAtUtc ?? claimedAt)
                .SetProperty(j => j.AttemptCount, j => j.AttemptCount + 1)
                .SetProperty(j => j.UpdatedAtUtc, claimedAt)
                .SetProperty(j => j.FailureCode, (string?)null)
                .SetProperty(j => j.SafeError, (string?)null), cancellationToken);

        return updated == 1;
    }

    public Task<bool> ConsumerKeyExistsAsync(Guid organizationId, string key, CancellationToken cancellationToken = default) =>
        dbContext.IdempotencyRecords.IgnoreQueryFilters().AnyAsync(r => r.OrganizationId == organizationId && r.Key == key, cancellationToken);

    public Task<SimulationJob?> FindByIdempotencyKeyAsync(Guid organizationId, Guid portfolioId, string idempotencyKey, CancellationToken cancellationToken = default) =>
        dbContext.SimulationJobs.FirstOrDefaultAsync(j =>
            j.OrganizationId == organizationId && j.PortfolioId == portfolioId && j.IdempotencyKey == idempotencyKey, cancellationToken);

    public Task<IdempotencyRecord?> FindIdempotencyRecordAsync(Guid organizationId, Guid portfolioId, string key, CancellationToken cancellationToken = default)
    {
        var storedKey = StoredIdempotencyKey(organizationId, portfolioId, key);
        return dbContext.IdempotencyRecords.FirstOrDefaultAsync(r => r.OrganizationId == organizationId && r.Key == storedKey, cancellationToken);
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try { await dbContext.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateException exception) when (IsUniquenessConflict(exception))
        {
            throw new SimulationJobConflictException(); // duplicate key, outbox id, or idempotency key raced another insert
        }
    }

    public static string StoredIdempotencyKey(Guid organizationId, Guid portfolioId, string callerKey) =>
        $"simulation.create:{organizationId:D}:{portfolioId:D}:{callerKey}";

    private static bool IsUniquenessConflict(DbUpdateException exception)
    {
        for (var current = exception.InnerException; current is not null; current = current.InnerException)
        {
            if (current is Npgsql.PostgresException pg && pg.SqlState == "23505") return true;
        }
        return exception.Message.Contains("23505", StringComparison.Ordinal) || exception.Message.Contains("duplicate key", StringComparison.OrdinalIgnoreCase);
    }
}
