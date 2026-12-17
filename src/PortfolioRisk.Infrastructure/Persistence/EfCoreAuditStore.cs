using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Domain.Identity;

namespace PortfolioRisk.Infrastructure.Persistence;

public sealed class EfCoreAuditStore(PortfolioRiskDbContext dbContext) : IAuditStore
{
    /// <summary>Writes immediately; security-sensitive transactional callers should use their own transaction + AuditLogs add.</summary>
    public async Task WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default)
    {
        dbContext.AuditLogs.Add(AuditLog.Create(Sanitize(auditEvent)));
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public static AuditEvent Sanitize(AuditEvent auditEvent)
    {
        return auditEvent with
        {
            PayloadJson = SanitizePayload(auditEvent.PayloadJson),
            CorrelationId = Truncate(auditEvent.CorrelationId, 128),
            TraceId = Truncate(auditEvent.TraceId, 128),
            IpAddress = Truncate(auditEvent.IpAddress, 64),
            UserAgent = Truncate(auditEvent.UserAgent, 512),
        };
    }

    public static string? SanitizePayload(string? payloadJson)
    {
        if (string.IsNullOrWhiteSpace(payloadJson)) return null;
        // Callers must not put sensitive fields here. We never log request bodies; retain only safe JSON + cap size.
        var lowered = payloadJson.ToLowerInvariant();
        string[] forbidden = ["password", "passwd", "secret", "token", "refresh", "jwt", "authorization", "connectionstring", "connection_string", "connection string", "connection-string", "apikey", "api_key"];
        if (forbidden.Any(lowered.Contains)) return null; // fail closed; don't try to sanitize sensitive audit payload
        return payloadJson.Length <= 16_384 ? payloadJson : payloadJson[..16_384];
    }

    private static string? Truncate(string? value, int max) => value is null ? null : value.Length <= max ? value : value[..max];
}
