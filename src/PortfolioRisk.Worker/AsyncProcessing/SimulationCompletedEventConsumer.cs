using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PortfolioRisk.Application.AsyncProcessing;
using PortfolioRisk.Application.RiskManagement;
using PortfolioRisk.Application.RiskOrchestration;
using PortfolioRisk.Domain.AsyncProcessing;
using PortfolioRisk.Domain;
using PortfolioRisk.Domain.Identity;
using PortfolioRisk.Infrastructure.AsyncProcessing;
using PortfolioRisk.Infrastructure.Persistence;

namespace PortfolioRisk.Worker.AsyncProcessing;

/// <summary>
/// Phase4H completion-event receipt consumer. Option A: durable `simulation.completed`
/// queue + minimal idempotent receipt. No external notification. No analytics change.
/// Consumes `SimulationCompletedEvent`; records one idempotency + one audit receipt per
/// `(organizationId, consumerKey)`. Duplicate delivery is safe. Retry + DLQ provided by RabbitMQ.
/// </summary>
public sealed class SimulationCompletedEventConsumer(
    IServiceScopeFactory scopeFactory,
    IMessageConsumer messageConsumer,
    RetryPolicy retryPolicy,
    IConfiguration configuration,
    ILogger<SimulationCompletedEventConsumer> logger) : BackgroundService
{
    private readonly RiskMonitoringMetrics _monitoring = RiskMonitoringMetrics.Shared;

    public RetryPolicy RetryPolicy { get; } = retryPolicy; // bounded backoff + DLQ verified at bus
    public IConfiguration Configuration { get; } = configuration; // connection from trusted runtime config; no payload secrets

    protected override async Task ExecuteAsync(CancellationToken stoppingToken) =>
        await messageConsumer.ConsumeAsync(RabbitMqContracts.SimulationCompletedQueue, ProcessMessageAsync, stoppingToken);

    public async Task ProcessMessageAsync(MessageEnvelope envelope, CancellationToken cancellationToken = default)
    {
        var started = Stopwatch.GetTimestamp(); var messageType = envelope.MessageType; var failed = false; var retryable = false;
        try { await ProcessMessageCoreAsync(envelope, cancellationToken); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception exception)
        {
            failed = true; retryable = RetryPolicy.IsRetryable(exception); var failureCode = FailureCode(exception);
            await MarkFailureAuditSafeAsync(envelope, exception, cancellationToken); // safe type-only audit; raw error not exposed
            if (exception is PoisonMessageException or UnsupportedSchemaVersionException or MessageContractException) throw; // poison → DLQ
            if (retryable) throw new RetryableMessageException("Simulation completion event processing failed; retry scheduled.", exception); // retry + backoff
            throw new PoisonMessageException("Simulation completion event processing failed.", exception); // terminal → DLQ
        }
        finally { _monitoring.Worker("simulation_completed_event", failed ? "failed" : "completed", messageType, failed ? "simulation_completed_event_failed" : string.Empty, Stopwatch.GetElapsedTime(started).TotalMilliseconds, retryable, failed); }
    }

    private async Task ProcessMessageCoreAsync(MessageEnvelope envelope, CancellationToken cancellationToken)
    {
        MessageContractValidator.Validate(envelope);
        if (envelope.SchemaVersion != MessageSchema.Version) throw new UnsupportedSchemaVersionException(envelope.MessageType, envelope.SchemaVersion);
        if (envelope.MessageType != nameof(SimulationCompletedEvent)) throw new PoisonMessageException("Unexpected message type.");
        if (envelope.PayloadHash != MessageSerialization.Sha256(envelope.Payload)) throw new PoisonMessageException("Payload hash mismatch.");
        var completed = MessageSerialization.Deserialize<SimulationCompletedEvent>(envelope.Payload);
        ValidateEvent(envelope, completed);

        var consumerKey = ConsumerIdempotencyKey(completed.SimulationJobId, envelope.MessageId);
        using var serviceScope = scopeFactory.CreateScope();
        var connectionString = PortfolioRiskPersistenceServiceCollectionExtensions.ResolveConnectionString(Configuration);
        var trustedTenant = new FixedTenantContext(completed.OrganizationId); // tenant from trusted message, never client HTTP
        var dbOptions = new DbContextOptionsBuilder<PortfolioRiskDbContext>(); if (string.IsNullOrWhiteSpace(connectionString)) dbOptions.UseNpgsql(); else dbOptions.UseNpgsql(connectionString);
        await using var trustedDb = new PortfolioRiskDbContext(dbOptions.Options, trustedTenant);
        var repository = new EfCoreSimulationJobRepository(trustedDb);

        if (await repository.ConsumerKeyExistsAsync(completed.OrganizationId, consumerKey, cancellationToken)) return; // at-least-once duplicate
        if (await trustedDb.IdempotencyRecords.IgnoreQueryFilters().AnyAsync(i => i.OrganizationId == completed.OrganizationId && i.Key == consumerKey, cancellationToken)) return;

        // Revalidate persisted trusted job + lineage. No JWT, HTTP claims, or client-controlled authority.
        if (!await trustedDb.Organizations.IgnoreQueryFilters().AnyAsync(o => o.Id == completed.OrganizationId && o.IsActive, cancellationToken)) throw new RiskForbiddenException(errorCode: "organization_inactive");
        var job = await trustedDb.SimulationJobs.IgnoreQueryFilters().FirstOrDefaultAsync(j => j.Id == completed.SimulationJobId && j.OrganizationId == completed.OrganizationId, cancellationToken)
            ?? throw new PoisonMessageException("Simulation job does not exist.");
        if (job.PortfolioId != completed.PortfolioId || job.RequestId != completed.RequestId || job.InitiatingUserId != completed.InitiatingUserId) throw new PoisonMessageException("Simulation event does not match persisted job.");
        if (job.CorrelationId != completed.CorrelationId || job.TraceId != completed.TraceId || job.IdempotencyKey != completed.IdempotencyKey) throw new PoisonMessageException("Simulation event trace/idempotency fields do not match persisted job.");
        if (job.TraceParent != completed.TraceParent || job.TraceState != completed.TraceState) throw new PoisonMessageException("Simulation event trace context does not match persisted job.");
        var portfolio = await trustedDb.Portfolios.IgnoreQueryFilters().FirstOrDefaultAsync(p => p.Id == completed.PortfolioId && p.OrganizationId == completed.OrganizationId, cancellationToken) ?? throw new PoisonMessageException("Portfolio does not exist.");
        if (portfolio.OrganizationId != completed.OrganizationId) throw new PoisonMessageException("Cross-tenant portfolio rejected.");
        if (job.Status != SimulationJobStatuses.Completed || string.IsNullOrWhiteSpace(job.ResultJson)) throw new PoisonMessageException("Simulation result does not exist.");
        // No separate `SimulationResult` scan; `MonteCarloSimulationConsumer` persisted `SimulationResult` + `job.ResultJson`.
        // Safe payload check; source event is generated server-side and contains no JWT/secrets.
        var scan = MessageSerialization.Serialize(completed).ToLowerInvariant();
        if (scan.Contains("jwt") || scan.Contains("secret") || scan.Contains("password") || scan.Contains("connectionstring")) throw new PoisonMessageException("Sensitive payload rejected.");

        var occurredAt = DateTimeOffset.UtcNow;
        repository.AddIdempotencyRecord(IdempotencyRecord.Create(
            completed.OrganizationId,
            consumerKey,
            envelope.PayloadHash,
            status: "recorded",
            responseSnapshotJson: MessageSerialization.Serialize(new Dictionary<string, object?> { ["simulationJobId"] = completed.SimulationJobId, ["result"] = "observed" }),
            createdAtUtc: occurredAt));
        repository.AddAudit(new AuditEvent(
            "simulation.completed.observed",
            nameof(SimulationJob),
            completed.SimulationJobId.ToString(),
            completed.OrganizationId,
            completed.InitiatingUserId,
            CorrelationId: completed.CorrelationId,
            TraceId: completed.TraceId,
            PayloadJson: MessageSerialization.Serialize(new Dictionary<string, object?>
            {
                ["simulationJobId"] = completed.SimulationJobId,
                ["result"] = "observed",
                ["messageType"] = nameof(SimulationCompletedEvent),
            }),
            OccurredAtUtc: occurredAt));

        try { await repository.SaveChangesAsync(cancellationToken); }
        catch (SimulationJobConflictException)
        {
            // Concurrent redelivery won; verify consumer key; duplicate-safe, no second output/audit claim.
            if (await repository.ConsumerKeyExistsAsync(completed.OrganizationId, consumerKey, cancellationToken)) return; throw;
        }
    }

    public static string ConsumerIdempotencyKey(Guid simulationJobId, Guid messageId) => $"simulation.completed.observed:{simulationJobId:D}:{messageId:D}";

    private static void ValidateEvent(MessageEnvelope envelope, SimulationCompletedEvent completed)
    {
        if (completed.SchemaVersion != MessageSchema.Version || envelope.SchemaVersion != MessageSchema.Version) throw new UnsupportedSchemaVersionException(envelope.MessageType, envelope.SchemaVersion);
        if (completed.MessageType != nameof(SimulationCompletedEvent)) throw new PoisonMessageException("Unexpected message type.");
        if (completed.OrganizationId == Guid.Empty || completed.PortfolioId == Guid.Empty || completed.RequestId == Guid.Empty || completed.InitiatingUserId == Guid.Empty || completed.SimulationJobId == Guid.Empty) throw new PoisonMessageException("Required trusted ids are missing.");
        if (completed.OrganizationId != envelope.OrganizationId || completed.PortfolioId != envelope.PortfolioId || completed.RequestId != envelope.RequestId) throw new PoisonMessageException("Envelope and event ids do not match.");
        if (string.IsNullOrWhiteSpace(completed.CorrelationId) || string.IsNullOrWhiteSpace(completed.TraceId) || string.IsNullOrWhiteSpace(completed.IdempotencyKey)) throw new PoisonMessageException("Correlation, trace, and idempotency keys are required.");
        if (completed.CorrelationId != envelope.CorrelationId || completed.TraceId != envelope.TraceId || completed.IdempotencyKey != envelope.IdempotencyKey) throw new PoisonMessageException("Envelope and event trace/idempotency fields do not match.");
        if (completed.TraceParent != envelope.TraceParent || completed.TraceState != envelope.TraceState) throw new PoisonMessageException("Envelope and event trace context do not match.");
    }

    private async Task MarkFailureAuditSafeAsync(MessageEnvelope envelope, Exception exception, CancellationToken cancellationToken)
    {
        try
        {
            SimulationCompletedEvent? completed; try { completed = MessageSerialization.Deserialize<SimulationCompletedEvent>(envelope.Payload); } catch { return; }
            if (completed.OrganizationId == Guid.Empty) return;
            var trustedTenant = new FixedTenantContext(completed.OrganizationId); var connectionString = PortfolioRiskPersistenceServiceCollectionExtensions.ResolveConnectionString(Configuration); var dbOptions = new DbContextOptionsBuilder<PortfolioRiskDbContext>(); if (string.IsNullOrWhiteSpace(connectionString)) dbOptions.UseNpgsql(); else dbOptions.UseNpgsql(connectionString); await using var db = new PortfolioRiskDbContext(dbOptions.Options, trustedTenant); var repository = new EfCoreSimulationJobRepository(db);
            repository.AddAudit(new AuditEvent("simulation.completed.evaluation_failed", nameof(SimulationJob), completed.SimulationJobId.ToString(), completed.OrganizationId, completed.InitiatingUserId == Guid.Empty ? null : completed.InitiatingUserId, CorrelationId: envelope.CorrelationId, TraceId: envelope.TraceId, PayloadJson: MessageSerialization.Serialize(new Dictionary<string, object?> { ["failureCode"] = FailureCode(exception), ["exceptionType"] = exception.GetType().Name }))); await repository.SaveChangesAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception markException) { logger.LogWarning("SimulationCompletedFailureAuditFailed ExceptionType={ExceptionType}", markException.GetType().FullName); } // no secrets
    }

    private static string FailureCode(Exception exception) => exception switch
    {
        RiskValidationException => "validation_error",
        RiskNotFoundException => "not_found",
        RiskForbiddenException forbidden => forbidden.ErrorCode,
        PoisonMessageException => "poison_message",
        UnsupportedSchemaVersionException => "unsupported_schema_version",
        MessageContractException => "invalid_message",
        _ => "simulation_completed_event_failed",
    };
}
