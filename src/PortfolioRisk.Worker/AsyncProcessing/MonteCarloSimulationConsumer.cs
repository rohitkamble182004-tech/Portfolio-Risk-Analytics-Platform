using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Application.AsyncProcessing;
using PortfolioRisk.Application.Authorization;
using PortfolioRisk.Application.Caching;
using PortfolioRisk.Application.RiskManagement;
using PortfolioRisk.Application.RiskOrchestration;
using PortfolioRisk.Domain;
using PortfolioRisk.Domain.AsyncProcessing;
using PortfolioRisk.Domain.Identity;
using PortfolioRisk.Infrastructure.AsyncProcessing;
using PortfolioRisk.Infrastructure.Persistence;
using PortfolioRisk.Infrastructure.PortfolioManagement;
using PortfolioRisk.Infrastructure.RiskOrchestration;

using SimulationResult = PortfolioRisk.Application.RiskOrchestration.SimulationResult;

namespace PortfolioRisk.Worker.AsyncProcessing;

public sealed class MonteCarloSimulationConsumer : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IMessageConsumer _messageConsumer;
    private readonly RetryPolicy _retryPolicy;
    private readonly IConfiguration _configuration;
    private readonly ILogger<MonteCarloSimulationConsumer> _logger;
    private readonly string _claimedBy;

    public MonteCarloSimulationConsumer(
        IServiceScopeFactory scopeFactory,
        IMessageConsumer messageConsumer,
        RetryPolicy retryPolicy,
        IConfiguration configuration,
        ILogger<MonteCarloSimulationConsumer> logger)
    {
        _scopeFactory = scopeFactory;
        _messageConsumer = messageConsumer;
        _retryPolicy = retryPolicy;
        _configuration = configuration;
        _logger = logger;
        _claimedBy = Environment.MachineName;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken) =>
        await _messageConsumer.ConsumeAsync(RabbitMqContracts.SimulationQueue, ProcessMessageAsync, stoppingToken);

    public async Task ProcessMessageAsync(MessageEnvelope envelope, CancellationToken cancellationToken = default)
    {
        try { await ProcessMessageCoreAsync(envelope, cancellationToken); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception exception)
        {
            await MarkSimulationJobFailedSafeAsync(envelope, exception, cancellationToken);
            var retryable = RetryPolicy.IsRetryable(exception);
            if (exception is PoisonMessageException or UnsupportedSchemaVersionException or MessageContractException) throw; // already poison; RabbitMQ DLQ
            if (retryable) throw new RetryableMessageException("Simulation processing failed; retry scheduled.", exception); // safe wrapper; raw detail not exposed
            throw new PoisonMessageException("Simulation processing failed.", exception); // terminal + DLQ according to policy
        }
    }

    private async Task ProcessMessageCoreAsync(MessageEnvelope envelope, CancellationToken cancellationToken)
    {
        MessageContractValidator.Validate(envelope);
        if (envelope.MessageType != nameof(RunMonteCarloSimulationCommand)) throw new PoisonMessageException("Unexpected message type.");
        if (envelope.PayloadHash != MessageSerialization.Sha256(envelope.Payload)) throw new PoisonMessageException("Payload hash mismatch.");

        var command = MessageSerialization.Deserialize<RunMonteCarloSimulationCommand>(envelope.Payload);
        ValidateCommand(envelope, command);
        var consumerKey = ConsumerIdempotencyKey(command.SimulationJobId, envelope.MessageId);
        var processingStarted = Stopwatch.GetTimestamp();

        using var serviceScope = _scopeFactory.CreateScope();
        var permissionService = serviceScope.ServiceProvider.GetRequiredService<IPermissionService>();
        var riskEngine = serviceScope.ServiceProvider.GetRequiredService<IRiskCalculationEngine>();
        var cacheService = serviceScope.ServiceProvider.GetRequiredService<ICacheService>();
        var cachePolicy = serviceScope.ServiceProvider.GetRequiredService<CachePolicy>();
        var riskOptions = serviceScope.ServiceProvider.GetRequiredService<RiskOrchestrationOptions>();

        var connectionString = PortfolioRiskPersistenceServiceCollectionExtensions.ResolveConnectionString(_configuration);
        var trustedTenant = new FixedTenantContext(command.OrganizationId);
        var dbOptions = new DbContextOptionsBuilder<PortfolioRiskDbContext>();
        if (string.IsNullOrWhiteSpace(connectionString)) dbOptions.UseNpgsql(); else dbOptions.UseNpgsql(connectionString);

        await using var trustedDb = new PortfolioRiskDbContext(dbOptions.Options, trustedTenant);
        var repository = new EfCoreSimulationJobRepository(trustedDb);

        // Find persisted trusted job, never trust payload-supplied tenant/user fields from a client.
        var job = await repository.FindAsync(command.SimulationJobId, command.OrganizationId, cancellationToken)
            ?? throw new PoisonMessageException("Simulation job does not exist."); // poison for wrong persisted linkage; no cross-tenant read
        if (job.Status == SimulationJobStatuses.Completed || job.Status == SimulationJobStatuses.Failed) return; // duplicate/terminal
        if (await repository.ConsumerKeyExistsAsync(job.OrganizationId, consumerKey, cancellationToken)) return; // consumer-side deduplication
        VerifyPersistedCommand(job, command);

        // Revalidation uses trusted persisted command + verified internal message only; no JWT/claims from HTTP.
        var organizationActive = await trustedDb.Organizations.IgnoreQueryFilters()
            .AnyAsync(o => o.Id == job.OrganizationId && o.IsActive, cancellationToken);
        if (!organizationActive) throw new RiskForbiddenException("Organization is not active.", "organization_inactive");
        var userActive = await trustedDb.Users.IgnoreQueryFilters().AnyAsync(u => u.Id == job.InitiatingUserId && u.IsActive, cancellationToken);
        if (!userActive) throw new RiskForbiddenException("User is not active.", "user_inactive");
        if (!await permissionService.IsActiveMemberAsync(job.InitiatingUserId, job.OrganizationId, cancellationToken)) throw new RiskForbiddenException(errorCode: "membership_denied");
        if (!await permissionService.HasPermissionAsync(job.InitiatingUserId, job.OrganizationId, PermissionConstants.SimulationRun, cancellationToken)) throw new RiskForbiddenException(errorCode: "permission_denied");

        var portfolio = await trustedDb.Portfolios.IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.Id == job.PortfolioId && p.OrganizationId == job.OrganizationId, cancellationToken)
            ?? throw new RiskNotFoundException(); // portfolio + organization + ownership + tenant + optional active checks
        if (portfolio.OrganizationId != job.OrganizationId) throw new RiskForbiddenException(errorCode: "cross_tenant_denied");

        SimulationRequest persistedRequest;
        try { persistedRequest = MessageSerialization.Deserialize<SimulationRequest>(job.RequestPayload); }
        catch (Exception exception) when (exception is PoisonMessageException or ArgumentException) { throw new PoisonMessageException("Persisted request payload is invalid.", exception); }
        var request = persistedRequest with { PortfolioId = job.PortfolioId };
        SimulationRequestValidator.Validate(request, riskOptions.MaxSimulations);

        // `TryClaimAsync` uses atomic conditional PostgreSQL UPDATE + claim token + stale lease recovery.
        var claimed = await repository.TryClaimAsync(job.Id, job.OrganizationId, _claimedBy, TimeSpan.FromSeconds(30), DateTimeOffset.UtcNow, cancellationToken);
        if (!claimed) return; // another worker completed/claimed it; duplicate delivery ack
        job = await repository.FindAsync(job.Id, job.OrganizationId, cancellationToken) ?? throw new RetryableMessageException("Claimed simulation job cannot be loaded.");

        var trustedCurrentUser = new FixedCurrentUser(job.InitiatingUserId, job.OrganizationId);
        var trustedMarketData = new DailyPriceRiskMarketDataProvider(trustedDb);
        var trustedRiskRepository = new EfCoreRiskCalculationRepository(trustedDb);
        var trustedPortfolioRepository = new EfCorePortfolioRepository(trustedDb);
        var application = new RiskApplicationService(
            riskEngine,
            trustedMarketData,
            trustedRiskRepository,
            trustedPortfolioRepository,
            permissionService,
            trustedTenant,
            trustedCurrentUser,
            riskOptions,
            cacheService,
            cachePolicy,
            serviceScope.ServiceProvider.GetService<RiskHistoryService>(),
            serviceScope.ServiceProvider.GetService<RiskLimitEvaluationService>());

        var requestContext = new RiskRequestContext(
            job.CorrelationId,
            job.TraceId,
            IpAddress: null,
            UserAgent: null,
            TraceParent: GetTraceParent(job),
            TraceState: GetTraceState(job),
            TraceContext: job.TraceContext);
        SimulationResult output;
        try
        {
            output = await application.RunSimulationAsync(request, requestContext, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        // Failure marking is handled by outer consumer catch for job + safe audit + retry/DLQ.
        // Calculation-level `simulation.failed` audit + `RiskCalculation.failed` are emitted inside `RiskApplicationService`.

        var resultJson = MessageSerialization.Serialize(output);
        var calculation = await trustedDb.RiskCalculations
            .Where(c => c.OrganizationId == job.OrganizationId && c.CorrelationId == job.CorrelationId && c.TraceId == job.TraceId && c.CalculationType == "simulation" && c.Status == RiskCalculationStatuses.Completed)
            .OrderByDescending(c => c.CreatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);
        var engineVersion = calculation?.EngineVersion ?? CacheKeyBuilder.EngineVersion;
        var calculationVersion = calculation?.CalculationVersion ?? CacheKeyBuilder.CalculationVersion;
        var completedAt = DateTimeOffset.UtcNow;
        var traceParent = GetTraceParent(job);
        var traceState = GetTraceState(job);

        var completionEvent = new SimulationCompletedEvent(
            job.Id,
            job.OrganizationId,
            job.PortfolioId,
            job.RequestId,
            job.InitiatingUserId,
            job.CorrelationId,
            job.TraceId,
            job.IdempotencyKey,
            output,
            completedAt,
            traceParent,
            traceState);
        var completionPayload = MessageSerialization.Serialize(completionEvent);
        repository.AddOutboxMessage(OutboxMessage.Create(
            job.OrganizationId,
            job.PortfolioId,
            aggregateId: job.Id,
            requestId: job.RequestId,
            correlationId: job.CorrelationId,
            traceId: job.TraceId,
            traceParent: traceParent,
            traceState: traceState,
            messageType: nameof(SimulationCompletedEvent),
            routingKey: RabbitMqContracts.RoutingSimulationCompleted,
            schemaVersion: MessageSchema.Version,
            payloadJson: completionPayload,
            payloadHash: MessageSerialization.Sha256(completionPayload),
            idempotencyKey: job.IdempotencyKey,
            createdAtUtc: completedAt,
            traceContext: job.TraceContext));
        repository.AddIdempotencyRecord(IdempotencyRecord.Create(
            job.OrganizationId,
            consumerKey,
            envelope.PayloadHash,
            status: "recorded",
            responseSnapshotJson: MessageSerialization.Serialize(new Dictionary<string, object?> { ["simulationId"] = job.Id, ["status"] = SimulationJobStatuses.Completed }),
            createdAtUtc: completedAt));
        repository.AddAudit(new AuditEvent(
            "simulation.job.completed",
            nameof(SimulationJob),
            job.Id.ToString(),
            job.OrganizationId,
            job.InitiatingUserId,
            CorrelationId: job.CorrelationId,
            TraceId: job.TraceId,
            PayloadJson: MessageSerialization.Serialize(new Dictionary<string, object?> { ["simulationId"] = job.Id, ["status"] = SimulationJobStatuses.Completed }),
            OccurredAtUtc: completedAt));
        job.MarkCompleted(resultJson, engineVersion, calculationVersion, completedAt, actualRandomSeed: calculation?.RandomSeed);
        await repository.SaveChangesAsync(cancellationToken); // result + job + event + audit + consumer idempotency saved safely; duplicate retries skipped
    }

    public static string ConsumerIdempotencyKey(Guid simulationJobId, Guid messageId) => $"simulation.process:{simulationJobId:D}:{messageId:D}";

    private static void ValidateCommand(MessageEnvelope envelope, RunMonteCarloSimulationCommand command)
    {
        if (command.SchemaVersion != MessageSchema.Version || envelope.SchemaVersion != MessageSchema.Version) throw new UnsupportedSchemaVersionException(command.MessageType, command.SchemaVersion);
        if (command.MessageType != nameof(RunMonteCarloSimulationCommand)) throw new PoisonMessageException("Unexpected message type.");
        if (command.SimulationJobId == Guid.Empty || command.OrganizationId == Guid.Empty || command.PortfolioId == Guid.Empty || command.RequestId == Guid.Empty || command.InitiatingUserId == Guid.Empty) throw new PoisonMessageException("Required trusted ids are missing.");
        if (command.OrganizationId != envelope.OrganizationId || command.PortfolioId != envelope.PortfolioId || command.RequestId != envelope.RequestId) throw new PoisonMessageException("Envelope and command ids do not match.");
        if (string.IsNullOrWhiteSpace(command.CorrelationId) || string.IsNullOrWhiteSpace(command.TraceId) || string.IsNullOrWhiteSpace(command.IdempotencyKey)) throw new PoisonMessageException("Correlation, trace, and idempotency keys are required.");
        // No JWT, password, secret, role/permission, organization override, user override, or tenant override is accepted.
    }

    private static void VerifyPersistedCommand(SimulationJob job, RunMonteCarloSimulationCommand command)
    {
        if (job.OrganizationId != command.OrganizationId || job.PortfolioId != command.PortfolioId || job.RequestId != command.RequestId || job.InitiatingUserId != command.InitiatingUserId) throw new PoisonMessageException("Command does not match persisted trusted job.");
        if (job.CorrelationId != command.CorrelationId || job.TraceId != command.TraceId || job.IdempotencyKey != command.IdempotencyKey) throw new PoisonMessageException("Command correlation/idempotency does not match persisted trusted job.");
        if (job.RequestPayload.Length == 0 || job.InputSnapshotHash.Length == 0) throw new PoisonMessageException("Persisted request snapshot is incomplete.");
        if (command.Request.PortfolioId is { } commandPortfolio && commandPortfolio != job.PortfolioId) throw new PoisonMessageException("Command request portfolio does not match persisted job."); // request itself remains untrusted; persisted snapshot wins
    }

    private static string? GetTraceParent(SimulationJob job) => job.TraceParent;
    private static string? GetTraceState(SimulationJob job) => job.TraceState;

    private async Task MarkSimulationJobFailedSafeAsync(MessageEnvelope envelope, Exception exception, CancellationToken cancellationToken)
    {
        try
        {
            RunMonteCarloSimulationCommand command;
            try { command = MessageSerialization.Deserialize<RunMonteCarloSimulationCommand>(envelope.Payload); }
            catch { return; } // no verified job id/organization id; RabbitMQ poison/DLQ still receives invalid message
            if (command.SimulationJobId == Guid.Empty || command.OrganizationId == Guid.Empty) return;

            var trustedTenant = new FixedTenantContext(command.OrganizationId);
            var connectionString = PortfolioRiskPersistenceServiceCollectionExtensions.ResolveConnectionString(_configuration);
            var dbOptions = new DbContextOptionsBuilder<PortfolioRiskDbContext>();
            if (string.IsNullOrWhiteSpace(connectionString)) dbOptions.UseNpgsql(); else dbOptions.UseNpgsql(connectionString);
            await using var db = new PortfolioRiskDbContext(dbOptions.Options, trustedTenant);
            var repository = new EfCoreSimulationJobRepository(db);
            var job = await repository.FindAsync(command.SimulationJobId, command.OrganizationId, cancellationToken);
            if (job is null || job.Status == SimulationJobStatuses.Completed || job.Status == SimulationJobStatuses.Failed) return;

            var retryable = RetryPolicy.IsRetryable(exception);
            var failureCode = FailureCode(exception);
            var safeError = SafeError(exception);
            var failedAt = DateTimeOffset.UtcNow;
            job.MarkFailed(failureCode, safeError, failedAt, retryable); // `MarkFailed` uses persisted `AttemptCount`, `MaxAttempts`, safe bounded message
            repository.AddAudit(new AuditEvent(
                "simulation.job.failed",
                nameof(SimulationJob),
                job.Id.ToString(),
                job.OrganizationId,
                command.InitiatingUserId == Guid.Empty ? null : command.InitiatingUserId,
                CorrelationId: string.IsNullOrWhiteSpace(envelope.CorrelationId) ? job.CorrelationId : envelope.CorrelationId,
                TraceId: string.IsNullOrWhiteSpace(envelope.TraceId) ? job.TraceId : envelope.TraceId,
                PayloadJson: MessageSerialization.Serialize(new Dictionary<string, object?>
                {
                    ["simulationId"] = job.Id,
                    ["status"] = job.Status,
                    ["failureCode"] = failureCode,
                    ["retryable"] = retryable,
                }),
                OccurredAtUtc: failedAt));
            await repository.SaveChangesAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception markException)
        {
            // Failed-event persistence itself cannot leak raw provider/secret data; RabbitMQ retry/DLQ still protects original message.
            LogSafe("simulation_job_failure_persist_failed", markException);
        }
    }

    private static string FailureCode(Exception exception) => exception switch
    {
        RiskValidationException => "validation_error",
        RiskInsufficientDataException => "insufficient_data",
        RiskNotFoundException => "not_found",
        RiskForbiddenException forbidden => forbidden.ErrorCode,
        RiskCalculationFailedException failed => failed.ErrorCode,
        OperationCanceledException => "cancelled",
        MessageContractException => "invalid_message",
        _ => "calculation_failed",
    };

    private static string SafeError(Exception exception) => SimulationJob.SafeErrorMessage(exception.Message);

    private void LogSafe(string eventName, Exception exception) =>
        _logger.LogWarning("{Event} ExceptionType={ExceptionType}", eventName, exception.GetType().FullName); // no raw payload/secret/key
}
