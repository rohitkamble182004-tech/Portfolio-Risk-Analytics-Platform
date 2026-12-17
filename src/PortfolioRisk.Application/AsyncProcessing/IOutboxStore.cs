using PortfolioRisk.Domain.AsyncProcessing;

namespace PortfolioRisk.Application.AsyncProcessing;

public interface IOutboxStore
{
    OutboxMessage Add(OutboxMessage message);
    Task SaveChangesAsync(CancellationToken cancellationToken = default);

    Task<List<OutboxMessage>> ClaimPendingAsync(
        int batchSize,
        string claimedBy,
        DateTimeOffset now,
        TimeSpan claimExpiry,
        CancellationToken cancellationToken = default);

    Task MarkPublishedAsync(Guid id, Guid claimToken, DateTimeOffset publishedAtUtc, CancellationToken cancellationToken = default);

    Task MarkFailedAsync(
        Guid id,
        Guid claimToken,
        string safeError,
        DateTimeOffset nextAttemptAtUtc,
        bool deadLettered = false,
        CancellationToken cancellationToken = default);

    Task<long> GetQueueDepthAsync(string queueName, CancellationToken cancellationToken = default);
}
