namespace PortfolioRisk.Domain.Identity;

public sealed class AuditLog
{
    private AuditLog()
    {
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid? OrganizationId { get; private set; }
    public Guid? ActorUserId { get; private set; }
    public string ActorType { get; private set; } = "user";
    public string Action { get; private set; } = string.Empty;
    public string EntityType { get; private set; } = string.Empty;
    public string? EntityId { get; private set; }
    public string? CorrelationId { get; private set; }
    public string? TraceId { get; private set; }
    public string? IpAddress { get; private set; }
    public string? UserAgent { get; private set; }
    public string? PayloadJson { get; private set; }
    public DateTimeOffset OccurredAtUtc { get; private set; }

    public static AuditLog Create(AuditEvent auditEvent) => new()
    {
        OrganizationId = auditEvent.OrganizationId,
        ActorUserId = auditEvent.ActorUserId,
        ActorType = auditEvent.ActorType,
        Action = auditEvent.Action,
        EntityType = auditEvent.EntityType,
        EntityId = auditEvent.EntityId,
        CorrelationId = auditEvent.CorrelationId,
        TraceId = auditEvent.TraceId,
        IpAddress = auditEvent.IpAddress,
        UserAgent = auditEvent.UserAgent,
        PayloadJson = auditEvent.PayloadJson,
        OccurredAtUtc = auditEvent.OccurredAtUtcValue,
    };
}

public sealed record AuditEvent(
    string Action,
    string EntityType,
    string? EntityId,
    Guid? OrganizationId = null,
    Guid? ActorUserId = null,
    string ActorType = "user",
    string? CorrelationId = null,
    string? TraceId = null,
    string? IpAddress = null,
    string? UserAgent = null,
    string? PayloadJson = null,
    DateTimeOffset? OccurredAtUtc = null)
{
    public DateTimeOffset OccurredAtUtcValue => (OccurredAtUtc ?? DateTimeOffset.UtcNow).ToUniversalTime();
}
