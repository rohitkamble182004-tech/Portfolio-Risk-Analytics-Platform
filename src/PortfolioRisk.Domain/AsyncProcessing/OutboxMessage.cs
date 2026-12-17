namespace PortfolioRisk.Domain.AsyncProcessing;

public sealed class OutboxMessage
{
    private OutboxMessage() { }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OrganizationId { get; private set; }
    public Guid? PortfolioId { get; private set; }
    public Guid AggregateId { get; private set; }
    public Guid RequestId { get; private set; }
    public string CorrelationId { get; private set; } = string.Empty;
    public string TraceId { get; private set; } = string.Empty;
    public string TraceContext { get; private set; } = "{}";
    public string? TraceParent { get; private set; }
    public string? TraceState { get; private set; }
    public string MessageType { get; private set; } = string.Empty;
    public string RoutingKey { get; private set; } = string.Empty;
    public int SchemaVersion { get; private set; } = 1;
    public string PayloadJson { get; private set; } = "{}";
    public string PayloadHash { get; private set; } = string.Empty;
    public string IdempotencyKey { get; private set; } = string.Empty;
    public string Status { get; private set; } = OutboxMessageStatuses.Pending;
    public int AttemptCount { get; private set; }
    public DateTimeOffset NextAttemptAtUtc { get; private set; }
    public DateTimeOffset? PublishedAtUtc { get; private set; }
    public string? LastError { get; private set; }
    public Guid? LockToken { get; private set; }
    public DateTimeOffset? LockedUntilUtc { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }
    public uint RowVersion { get; private set; }
    public string? ClaimedBy { get; private set; }

    public static OutboxMessage Create(
        Guid organizationId,
        Guid? portfolioId,
        Guid aggregateId,
        Guid requestId,
        string correlationId,
        string traceId,
        string? traceParent,
        string? traceState,
        string messageType,
        string routingKey,
        int schemaVersion,
        string payloadJson,
        string payloadHash,
        string idempotencyKey,
        DateTimeOffset createdAtUtc,
        Guid? id = null,
        string? traceContext = null)
    {
        var now = createdAtUtc.ToUniversalTime();
        return new OutboxMessage
        {
            Id = id ?? Guid.NewGuid(),
            OrganizationId = organizationId,
            PortfolioId = portfolioId,
            AggregateId = aggregateId,
            RequestId = requestId,
            CorrelationId = Required(correlationId, nameof(correlationId), 128),
            TraceId = Required(traceId, nameof(traceId), 128),
            TraceParent = Truncate(traceParent, 256),
            TraceState = Truncate(traceState, 256),
            TraceContext = string.IsNullOrWhiteSpace(traceContext) ? "{}" : traceContext,
            MessageType = Required(messageType, nameof(messageType), 128),
            RoutingKey = Required(routingKey, nameof(routingKey), 256),
            SchemaVersion = schemaVersion > 0 ? schemaVersion : throw new ArgumentOutOfRangeException(nameof(schemaVersion)),
            PayloadJson = string.IsNullOrWhiteSpace(payloadJson) ? throw new ArgumentException("Value is required.", nameof(payloadJson)) : payloadJson,
            PayloadHash = Required(payloadHash, nameof(payloadHash), 128),
            IdempotencyKey = Required(idempotencyKey, nameof(idempotencyKey), 256),
            NextAttemptAtUtc = now,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };
    }

    public void MarkPublished(DateTimeOffset publishedAtUtc)
    {
        PublishedAtUtc = publishedAtUtc.ToUniversalTime();
        Status = OutboxMessageStatuses.Published;
        UpdatedAtUtc = PublishedAtUtc.Value;
        LastError = null;
        ClearClaim();
    }

    public void MarkFailed(string safeError, DateTimeOffset nextAttemptAtUtc, DateTimeOffset updatedAtUtc, bool deadLettered = false)
    {
        LastError = Required(SafeError(safeError), nameof(safeError), 512);
        NextAttemptAtUtc = nextAttemptAtUtc.ToUniversalTime();
        UpdatedAtUtc = updatedAtUtc.ToUniversalTime();
        Status = deadLettered ? OutboxMessageStatuses.DeadLettered : OutboxMessageStatuses.Retry;
        ClearClaim();
    }

    public void ReleaseClaim(DateTimeOffset updatedAtUtc)
    {
        UpdatedAtUtc = updatedAtUtc.ToUniversalTime();
        ClearClaim();
    }

    private void ClearClaim()
    {
        LockedUntilUtc = null;
        ClaimedBy = null;
        LockToken = null;
    }

    public static string SafeError(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "Message publishing failed.";
        var trimmed = value.Trim();
        string[] sensitive = ["password", "passwd", "secret", "token", "jwt", "authorization", "connectionstring", "connection_string", "connection string", "apikey", "api_key"];
        if (sensitive.Any(marker => trimmed.Contains(marker, StringComparison.OrdinalIgnoreCase))) return "Sensitive details omitted.";
        return trimmed.Length <= 512 ? trimmed : trimmed[..512];
    }

    private static string Required(string value, string name, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("Value is required.", name);
        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }

    private static string? Truncate(string? value, int maxLength) => value is null || value.Length <= maxLength ? value : value[..maxLength];
}

public static class OutboxMessageStatuses
{
    public const string Pending = "pending";
    public const string Publishing = "publishing";
    public const string Published = "published";
    public const string Retry = "retry";
    public const string DeadLettered = "dead_lettered";
    public const string Failed = "failed";
}
