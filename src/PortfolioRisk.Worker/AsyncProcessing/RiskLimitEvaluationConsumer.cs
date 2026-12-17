using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Application.AsyncProcessing;
using PortfolioRisk.Application.Authorization;
using PortfolioRisk.Application.RiskManagement;
using PortfolioRisk.Application.RiskOrchestration;
using PortfolioRisk.Domain;
using PortfolioRisk.Domain.Identity;
using PortfolioRisk.Domain.RiskManagement;
using PortfolioRisk.Infrastructure.AsyncProcessing;
using PortfolioRisk.Infrastructure.Persistence;

namespace PortfolioRisk.Worker.AsyncProcessing;

public sealed class RiskLimitEvaluationConsumer(
    IServiceScopeFactory scopeFactory,
    IMessageConsumer messageConsumer,
    RetryPolicy retryPolicy,
    IConfiguration configuration,
    ILogger<RiskLimitEvaluationConsumer> logger) : BackgroundService
{
    private readonly RiskMonitoringMetrics _monitoring = RiskMonitoringMetrics.Shared;

    public RetryPolicy RetryPolicy { get; } = retryPolicy; // explicitly retained; RabbitMQ applies retry + DLQ
    public IConfiguration Configuration { get; } = configuration; // no secrets in payload; shared worker persistence config

    protected override async Task ExecuteAsync(CancellationToken stoppingToken) =>
        await messageConsumer.ConsumeAsync(RabbitMqContracts.RiskLimitQueue, ProcessMessageAsync, stoppingToken);

    public async Task ProcessMessageAsync(MessageEnvelope envelope, CancellationToken cancellationToken = default)
    {
        var started = Stopwatch.GetTimestamp(); var messageType = envelope.MessageType; var failed = false; var retryable = false;
        try { await ProcessMessageCoreAsync(envelope, cancellationToken); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception exception)
        {
            failed = true; retryable = RetryPolicy.IsRetryable(exception); var failureCode = FailureCode(exception);
            _monitoring.RiskLimitEvaluation(nameof(RiskLimitBreachedEvent), "failed", failureCode: failureCode); // emits `risk.limit.evaluation_failed`; safe tags only
            await MarkFailureAuditSafeAsync(envelope, exception, cancellationToken); // safe audit; raw provider error not exposed

            if (exception is PoisonMessageException or UnsupportedSchemaVersionException or MessageContractException or RiskValidationException or RiskNotFoundException or RiskForbiddenException) throw; // poison/non-retryable DLQ
            if (retryable) throw new RetryableMessageException("Risk limit event processing failed; retry scheduled.", exception); throw new PoisonMessageException("Risk limit event processing failed.", exception); // safe retry + DLQ
        }
        finally { _monitoring.Worker("risk_limit_event", failed ? "failed" : "completed", messageType, failed ? "risk_limit_event_failed" : string.Empty, Stopwatch.GetElapsedTime(started).TotalMilliseconds, retryable, failed); }
    }

    private async Task ProcessMessageCoreAsync(MessageEnvelope envelope, CancellationToken cancellationToken)
    {
        MessageContractValidator.Validate(envelope);
        if (envelope.SchemaVersion != MessageSchema.Version) throw new UnsupportedSchemaVersionException(envelope.MessageType, envelope.SchemaVersion);
        if (envelope.MessageType != nameof(RiskLimitBreachedEvent)) throw new PoisonMessageException("Unexpected message type.");
        if (envelope.PayloadHash != MessageSerialization.Sha256(envelope.Payload)) throw new PoisonMessageException("Payload hash mismatch.");
        var riskEvent = MessageSerialization.Deserialize<RiskLimitBreachedEvent>(envelope.Payload);
        ValidateEvent(envelope, riskEvent);

        var consumerKey = ConsumerIdempotencyKey(riskEvent.BreachId, envelope.MessageId);
        using var serviceScope = scopeFactory.CreateScope();
        var permissionService = serviceScope.ServiceProvider.GetRequiredService<IPermissionService>();
        var connectionString = PortfolioRiskPersistenceServiceCollectionExtensions.ResolveConnectionString(Configuration);
        var trustedTenant = new FixedTenantContext(riskEvent.OrganizationId);
        var dbOptions = new DbContextOptionsBuilder<PortfolioRiskDbContext>(); if (string.IsNullOrWhiteSpace(connectionString)) dbOptions.UseNpgsql(); else dbOptions.UseNpgsql(connectionString);
        await using var trustedDb = new PortfolioRiskDbContext(dbOptions.Options, trustedTenant);
        var repository = new EfCoreSimulationJobRepository(trustedDb);

        if (await repository.ConsumerKeyExistsAsync(riskEvent.OrganizationId, consumerKey, cancellationToken)) return; // duplicate-safe, at-least-once
        if (await trustedDb.IdempotencyRecords.IgnoreQueryFilters().AnyAsync(i => i.OrganizationId == riskEvent.OrganizationId && i.Key == consumerKey, cancellationToken)) return;

        // Revalidate trusted persisted event + active tenant/user/membership + `RiskLimitsRead` + `Portfolio.OrganizationId`. No JWT/HTTP claims.
        if (!await trustedDb.Organizations.IgnoreQueryFilters().AnyAsync(o => o.Id == riskEvent.OrganizationId && o.IsActive, cancellationToken)) throw new RiskForbiddenException(errorCode: "organization_inactive");
        if (!await trustedDb.Users.IgnoreQueryFilters().AnyAsync(u => u.Id == riskEvent.InitiatingUserId && u.IsActive, cancellationToken)) throw new RiskForbiddenException(errorCode: "user_inactive");
        if (!await permissionService.IsActiveMemberAsync(riskEvent.InitiatingUserId, riskEvent.OrganizationId, cancellationToken)) throw new RiskForbiddenException(errorCode: "membership_denied");
        if (!await permissionService.HasPermissionAsync(riskEvent.InitiatingUserId, riskEvent.OrganizationId, PermissionConstants.RiskLimitsRead, cancellationToken)) throw new RiskForbiddenException(errorCode: "permission_denied");
        var portfolio = await trustedDb.Portfolios.IgnoreQueryFilters().FirstOrDefaultAsync(p => p.Id == riskEvent.PortfolioId && p.OrganizationId == riskEvent.OrganizationId, cancellationToken) ?? throw new RiskNotFoundException();
        if (portfolio.OrganizationId != riskEvent.OrganizationId) throw new RiskForbiddenException(errorCode: "cross_tenant_denied");

        var breach = await trustedDb.RiskLimitBreaches.IgnoreQueryFilters().FirstOrDefaultAsync(
            b => b.Id == riskEvent.BreachId && b.OrganizationId == riskEvent.OrganizationId && b.PortfolioId == riskEvent.PortfolioId && b.RiskLimitId == riskEvent.RiskLimitId,
            cancellationToken) ?? throw new PoisonMessageException("Risk limit breach does not exist.");
        if (breach.CorrelationId != riskEvent.CorrelationId || breach.TraceId != riskEvent.TraceId || breach.RequestId != riskEvent.RequestId) throw new PoisonMessageException("Risk event does not match persisted breach.");
        if (breach.RiskHistoryId != riskEvent.RiskHistoryId || breach.SourceRiskCalculationId != riskEvent.SourceRiskCalculationId || breach.IdempotencyKey != riskEvent.IdempotencyKey) throw new PoisonMessageException("Risk event lineage does not match persisted breach."); // `RiskHistoryId`, `SourceRiskCalculationId`, `RiskLimitId`, `BreachId`, `PayloadHash`, `IdempotencyKey`
        var historyExists = await trustedDb.RiskHistory.IgnoreQueryFilters().AnyAsync(
            h => h.Id == riskEvent.RiskHistoryId && h.OrganizationId == riskEvent.OrganizationId && h.PortfolioId == riskEvent.PortfolioId && h.SourceRiskCalculationId == riskEvent.SourceRiskCalculationId,
            cancellationToken);
        if (!historyExists) throw new PoisonMessageException("Risk history does not exist.");
        if (breach.SafeMessage.Contains("secret", StringComparison.OrdinalIgnoreCase) || breach.SafeMessage.Contains("jwt", StringComparison.OrdinalIgnoreCase)) throw new PoisonMessageException("Sensitive payload rejected."); // defense in depth

        var occurredAt = DateTimeOffset.UtcNow;
        repository.AddIdempotencyRecord(IdempotencyRecord.Create(
            riskEvent.OrganizationId,
            consumerKey,
            envelope.PayloadHash,
            status: "recorded",
            responseSnapshotJson: MessageSerialization.Serialize(new Dictionary<string, object?> { ["breachId"] = breach.Id, ["result"] = "observed" }),
            createdAtUtc: occurredAt));
        repository.AddAudit(new AuditEvent(
            "risk.limit.breached.observed",
            nameof(RiskLimitBreach),
            breach.Id.ToString(),
            riskEvent.OrganizationId,
            riskEvent.InitiatingUserId,
            CorrelationId: riskEvent.CorrelationId,
            TraceId: riskEvent.TraceId,
            PayloadJson: MessageSerialization.Serialize(new Dictionary<string, object?>
            {
                ["breachId"] = breach.Id,
                ["riskLimitId"] = breach.RiskLimitId,
                ["failureCode"] = breach.FailureCode,
                ["severity"] = breach.Severity,
                ["result"] = "observed",
            }),
            OccurredAtUtc: occurredAt));
        await repository.SaveChangesAsync(cancellationToken);
        _monitoring.RiskLimitEvaluation(breach.CalculationType, "observed", breach.Severity, breach.Metric, breach.LimitType, breach.FailureCode);
    }

    public static string ConsumerIdempotencyKey(Guid breachId, Guid messageId) => $"risk.limit.breached.observed:{breachId:D}:{messageId:D}";

    private static void ValidateEvent(MessageEnvelope envelope, RiskLimitBreachedEvent riskEvent)
    {
        if (riskEvent.SchemaVersion != MessageSchema.Version || envelope.SchemaVersion != MessageSchema.Version) throw new UnsupportedSchemaVersionException(envelope.MessageType, envelope.SchemaVersion);
        if (riskEvent.MessageType != nameof(RiskLimitBreachedEvent)) throw new PoisonMessageException("Unexpected message type.");
        if (riskEvent.OrganizationId == Guid.Empty || riskEvent.PortfolioId == Guid.Empty || riskEvent.RequestId == Guid.Empty || riskEvent.InitiatingUserId == Guid.Empty) throw new PoisonMessageException("Required trusted ids are missing.");
        if (riskEvent.RiskLimitId == Guid.Empty || riskEvent.BreachId == Guid.Empty || riskEvent.RiskHistoryId == Guid.Empty || riskEvent.SourceRiskCalculationId == Guid.Empty) throw new PoisonMessageException("Required risk-limit ids are missing.");
        if (riskEvent.OrganizationId != envelope.OrganizationId || riskEvent.PortfolioId != envelope.PortfolioId || riskEvent.RequestId != envelope.RequestId) throw new PoisonMessageException("Envelope and event ids do not match.");
        if (string.IsNullOrWhiteSpace(riskEvent.CorrelationId) || string.IsNullOrWhiteSpace(riskEvent.TraceId) || string.IsNullOrWhiteSpace(riskEvent.IdempotencyKey)) throw new PoisonMessageException("Correlation, trace, and idempotency keys are required.");
        if (riskEvent.CorrelationId != envelope.CorrelationId || riskEvent.TraceId != envelope.TraceId || riskEvent.IdempotencyKey != envelope.IdempotencyKey) throw new PoisonMessageException("Envelope and event trace/idempotency fields do not match.");
    }

    private async Task MarkFailureAuditSafeAsync(MessageEnvelope envelope, Exception exception, CancellationToken cancellationToken)
    {
        try
        {
            RiskLimitBreachedEvent? riskEvent; try { riskEvent = MessageSerialization.Deserialize<RiskLimitBreachedEvent>(envelope.Payload); } catch { return; }
            if (riskEvent.OrganizationId == Guid.Empty) return;
            var trustedTenant = new FixedTenantContext(riskEvent.OrganizationId); var connectionString = PortfolioRiskPersistenceServiceCollectionExtensions.ResolveConnectionString(Configuration); var dbOptions = new DbContextOptionsBuilder<PortfolioRiskDbContext>(); if (string.IsNullOrWhiteSpace(connectionString)) dbOptions.UseNpgsql(); else dbOptions.UseNpgsql(connectionString); await using var db = new PortfolioRiskDbContext(dbOptions.Options, trustedTenant); var repository = new EfCoreSimulationJobRepository(db);
            repository.AddAudit(new AuditEvent("risk.limit.evaluation_failed", nameof(RiskLimitBreach), riskEvent.BreachId.ToString(), riskEvent.OrganizationId, riskEvent.InitiatingUserId == Guid.Empty ? null : riskEvent.InitiatingUserId, CorrelationId: envelope.CorrelationId, TraceId: envelope.TraceId, PayloadJson: MessageSerialization.Serialize(new Dictionary<string, object?> { ["failureCode"] = FailureCode(exception), ["exceptionType"] = exception.GetType().Name }))); await repository.SaveChangesAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception markException) { logger.LogWarning("RiskLimitFailureAuditFailed ExceptionType={ExceptionType}", markException.GetType().FullName); } // no secrets
    }

    private static string FailureCode(Exception exception) => exception switch
    {
        RiskValidationException => "validation_error",
        RiskNotFoundException => "not_found",
        RiskForbiddenException forbidden => forbidden.ErrorCode,
        RiskCalculationFailedException failed => failed.ErrorCode,
        PoisonMessageException => "poison_message",
        UnsupportedSchemaVersionException => "unsupported_schema_version",
        MessageContractException => "invalid_message",
        _ => "risk_limit_evaluation_failed",
    };
}
