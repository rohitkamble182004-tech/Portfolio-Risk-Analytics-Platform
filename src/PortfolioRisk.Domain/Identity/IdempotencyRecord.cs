namespace PortfolioRisk.Domain.Identity;

public sealed class IdempotencyRecord
{
    private IdempotencyRecord()
    {
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OrganizationId { get; private set; }
    public string Key { get; private set; } = string.Empty;
    public string RequestHash { get; private set; } = string.Empty;
    public string Status { get; private set; } = string.Empty;
    public string? ResponseSnapshotJson { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset? ExpiresAtUtc { get; private set; }
    public uint RowVersion { get; private set; }

    public static IdempotencyRecord Create(
        Guid organizationId,
        string key,
        string requestHash,
        string status,
        string? responseSnapshotJson,
        DateTimeOffset createdAtUtc,
        DateTimeOffset? expiresAtUtc = null,
        Guid? id = null)
    {
        if (organizationId == Guid.Empty) throw new ArgumentException("Value is required.", nameof(organizationId));
        if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("Value is required.", nameof(key));
        if (key.Length > 256) throw new ArgumentException("Idempotency key cannot exceed 256 characters.", nameof(key));
        if (string.IsNullOrWhiteSpace(requestHash)) throw new ArgumentException("Value is required.", nameof(requestHash));
        if (string.IsNullOrWhiteSpace(status)) throw new ArgumentException("Value is required.", nameof(status));
        return new IdempotencyRecord
        {
            Id = id ?? Guid.NewGuid(),
            OrganizationId = organizationId,
            Key = key.Trim(),
            RequestHash = requestHash.Trim(),
            Status = status.Trim(),
            ResponseSnapshotJson = responseSnapshotJson,
            CreatedAtUtc = createdAtUtc.ToUniversalTime(),
            ExpiresAtUtc = expiresAtUtc?.ToUniversalTime(),
        };
    }
}
