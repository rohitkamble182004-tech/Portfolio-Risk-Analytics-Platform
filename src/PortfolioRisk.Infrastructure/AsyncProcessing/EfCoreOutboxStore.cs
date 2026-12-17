using Microsoft.EntityFrameworkCore;
using PortfolioRisk.Application.AsyncProcessing;
using PortfolioRisk.Domain.AsyncProcessing;
using PortfolioRisk.Infrastructure.Persistence;

namespace PortfolioRisk.Infrastructure.AsyncProcessing;

public sealed class EfCoreOutboxStore(PortfolioRiskDbContext dbContext) : IOutboxStore
{
    public OutboxMessage Add(OutboxMessage message) => dbContext.OutboxMessages.Add(message).Entity;
    public Task SaveChangesAsync(CancellationToken cancellationToken = default) => dbContext.SaveChangesAsync(cancellationToken);

    public async Task<List<OutboxMessage>> ClaimPendingAsync(
        int batchSize,
        string claimedBy,
        DateTimeOffset now,
        TimeSpan claimExpiry,
        CancellationToken cancellationToken = default)
    {
        var size = Math.Clamp(batchSize, 1, 100);
        var lockToken = Guid.NewGuid();
        var lockedUntil = now.ToUniversalTime() + (claimExpiry <= TimeSpan.Zero ? TimeSpan.FromSeconds(30) : claimExpiry);
        var safeClaimedBy = string.IsNullOrWhiteSpace(claimedBy) ? "worker" : claimedBy.Trim()[..Math.Min(claimedBy.Trim().Length, 128)];
        var claimedAt = now.ToUniversalTime();

        // Atomic PostgreSQL claim + commit: SKIP LOCKED prevents concurrent publishers claiming same row.
        return await dbContext.OutboxMessages
            .FromSqlInterpolated($"""
                WITH claimable AS (
                    SELECT id
                    FROM outbox_messages
                    WHERE published_at_utc IS NULL
                      AND status <> 'dead_lettered'
                      AND status <> 'published'
                      AND next_attempt_at_utc <= {claimedAt}
                      AND (locked_until_utc IS NULL OR locked_until_utc < {claimedAt})
                    ORDER BY created_at_utc
                    LIMIT {size}
                    FOR UPDATE SKIP LOCKED
                )
                UPDATE outbox_messages
                SET status = 'publishing',
                    attempt_count = attempt_count + 1,
                    lock_token = {lockToken},
                    locked_until_utc = {lockedUntil},
                    claimed_by = {safeClaimedBy},
                    updated_at_utc = {claimedAt}
                FROM claimable
                WHERE outbox_messages.id = claimable.id
                RETURNING outbox_messages.*, outbox_messages.xmin
                """)
            .IgnoreQueryFilters()
            .ToListAsync(cancellationToken);
    }

    public async Task MarkPublishedAsync(Guid id, Guid claimToken, DateTimeOffset publishedAtUtc, CancellationToken cancellationToken = default)
    {
        var publishedAt = publishedAtUtc.ToUniversalTime();
        var updated = await dbContext.OutboxMessages.IgnoreQueryFilters()
            .Where(o => o.Id == id && o.LockToken == claimToken && o.Status == OutboxMessageStatuses.Publishing && o.PublishedAtUtc == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(o => o.Status, OutboxMessageStatuses.Published)
                .SetProperty(o => o.PublishedAtUtc, publishedAt)
                .SetProperty(o => o.UpdatedAtUtc, publishedAt)
                .SetProperty(o => o.LastError, (string?)null)
                .SetProperty(o => o.LockToken, (Guid?)null)
                .SetProperty(o => o.LockedUntilUtc, (DateTimeOffset?)null)
                .SetProperty(o => o.ClaimedBy, (string?)null), cancellationToken);

        if (updated == 0)
        {
            // A safe redelivery/duplicate marker is not an error if already published. Unknown claims are not silently overwritten.
            var alreadyPublished = await dbContext.OutboxMessages.IgnoreQueryFilters()
                .AnyAsync(o => o.Id == id && o.Status == OutboxMessageStatuses.Published && o.PublishedAtUtc != null, cancellationToken);
            if (!alreadyPublished) throw new InvalidOperationException("Outbox claim was lost before marking published.");
        }
    }

    public async Task MarkFailedAsync(
        Guid id,
        Guid claimToken,
        string safeError,
        DateTimeOffset nextAttemptAtUtc,
        bool deadLettered = false,
        CancellationToken cancellationToken = default)
    {
        var updatedAt = DateTimeOffset.UtcNow;
        var nextAttempt = nextAttemptAtUtc.ToUniversalTime();
        var status = deadLettered ? OutboxMessageStatuses.DeadLettered : OutboxMessageStatuses.Retry;
        var error = OutboxMessage.SafeError(string.IsNullOrWhiteSpace(safeError) ? "Message publishing failed." : safeError);

        var updated = await dbContext.OutboxMessages.IgnoreQueryFilters()
            .Where(o => o.Id == id && o.LockToken == claimToken && o.Status == OutboxMessageStatuses.Publishing && o.PublishedAtUtc == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(o => o.Status, status)
                .SetProperty(o => o.NextAttemptAtUtc, nextAttempt)
                .SetProperty(o => o.UpdatedAtUtc, updatedAt)
                .SetProperty(o => o.LastError, error)
                .SetProperty(o => o.LockToken, (Guid?)null)
                .SetProperty(o => o.LockedUntilUtc, (DateTimeOffset?)null)
                .SetProperty(o => o.ClaimedBy, (string?)null), cancellationToken);

        if (updated == 0)
        {
            var alreadyPublished = await dbContext.OutboxMessages.IgnoreQueryFilters().AnyAsync(o => o.Id == id && o.Status == OutboxMessageStatuses.Published, cancellationToken);
            if (!alreadyPublished) throw new InvalidOperationException("Outbox claim was lost before marking failed.");
        }
    }

    public async Task<long> GetQueueDepthAsync(string queueName, CancellationToken cancellationToken = default)
    {
        _ = queueName; // no external inspection; return durable pending outbox count, not secrets/keys
        return await dbContext.OutboxMessages.IgnoreQueryFilters().CountAsync(o =>
            o.PublishedAtUtc == null && o.Status != OutboxMessageStatuses.DeadLettered && o.Status != OutboxMessageStatuses.Published, cancellationToken);
    }
}
