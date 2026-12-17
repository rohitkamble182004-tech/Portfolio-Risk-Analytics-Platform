using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Application.Authorization;
using PortfolioRisk.Application.PortfolioManagement;
using PortfolioRisk.Application.RiskOrchestration;
using PortfolioRisk.Domain.AsyncProcessing;
using PortfolioRisk.Domain.Identity;

namespace PortfolioRisk.Application.AsyncProcessing;

public sealed class SimulationJobService(
    ISimulationJobRepository repository,
    IPortfolioRepository portfolioRepository,
    IPermissionService permissionService,
    ITenantContext tenantContext,
    ICurrentUser currentUser,
    RiskOrchestrationOptions riskOptions,
    RetryPolicy retryPolicy)
{
    public async Task<SimulationJobCreatedResponse> CreateAsync(
        Guid portfolioId,
        SimulationRequest request,
        string? idempotencyKey,
        SimulationJobRequestContext context,
        CancellationToken cancellationToken = default)
    {
        var (organizationId, actorUserId) = await RequirePermissionAsync(PermissionConstants.SimulationRun, cancellationToken);
        if (portfolioId == Guid.Empty) throw new RiskValidationException("portfolioId cannot be empty.");
        ArgumentNullException.ThrowIfNull(request);

        var effectiveRequest = request with { PortfolioId = portfolioId };
        SimulationRequestValidator.Validate(effectiveRequest, riskOptions.MaxSimulations);

        var portfolio = await portfolioRepository.FindAsync(portfolioId, organizationId, cancellationToken)
            ?? throw new RiskNotFoundException();
        if (portfolio.OrganizationId != organizationId) throw new RiskForbiddenException(errorCode: "cross_tenant_denied"); // defense in depth; verified org only

        var callerKey = NormalizeIdempotencyKey(idempotencyKey);
        var storedKey = StoredIdempotencyKey(organizationId, portfolioId, callerKey);
        var requestJson = MessageSerialization.Serialize(effectiveRequest);
        var requestHash = MessageSerialization.Sha256(requestJson);

        var existing = await repository.FindByIdempotencyKeyAsync(organizationId, portfolioId, callerKey, cancellationToken);
        if (existing is not null)
        {
            var existingRecord = await repository.FindIdempotencyRecordAsync(organizationId, portfolioId, callerKey, cancellationToken);
            EnsureMatchingIdempotency(existing, existingRecord, requestHash);
            return CreatedResponse(existing, callerKey, idempotencyReplay: true);
        }
        var existingRecordOnly = await repository.FindIdempotencyRecordAsync(organizationId, portfolioId, callerKey, cancellationToken);
        if (existingRecordOnly is not null)
        {
            if (!string.Equals(existingRecordOnly.RequestHash, requestHash, StringComparison.OrdinalIgnoreCase)) throw new SimulationJobConflictException();
            var replayJob = await repository.FindByIdempotencyKeyAsync(organizationId, portfolioId, callerKey, cancellationToken);
            if (replayJob is not null)
            {
                EnsureMatchingIdempotency(replayJob, existingRecordOnly, requestHash);
                return CreatedResponse(replayJob, callerKey, idempotencyReplay: true);
            }
            throw new SimulationJobConflictException("Idempotency key exists but its original job cannot be loaded.", "idempotency_conflict");
        }

        var now = DateTimeOffset.UtcNow;
        var requestId = Guid.NewGuid();
        var simulationJobId = Guid.NewGuid();
        var correlationId = MessageSerialization.SafeCorrelation(context.CorrelationId, requestId.ToString("N"));
        var traceId = MessageSerialization.SafeCorrelation(context.TraceId, requestId.ToString("N"));
        var traceParent = SafeOptional(context.TraceParent, 256);
        var traceState = SafeOptional(context.TraceState, 256);
        var traceContext = MessageSerialization.Serialize(new Dictionary<string, object?>
        {
            ["traceId"] = traceId,
            ["traceParent"] = traceParent,
            ["traceState"] = traceState,
            ["correlationId"] = correlationId,
        });

        var job = SimulationJob.Create(
            organizationId,
            portfolioId,
            requestId,
            actorUserId,
            correlationId,
            traceId,
            traceParent,
            traceState,
            callerKey,
            requestHash,
            requestJson,
            effectiveRequest.RandomSeed,
            now,
            retryPolicy.MaxAttempts,
            simulationJobId,
            traceContext);
        repository.Add(job);

        var command = new RunMonteCarloSimulationCommand(
            SimulationJobId: job.Id,
            OrganizationId: organizationId,
            PortfolioId: portfolioId,
            RequestId: requestId,
            InitiatingUserId: actorUserId,
            CorrelationId: correlationId,
            TraceId: traceId,
            TraceParent: traceParent,
            TraceState: traceState,
            IdempotencyKey: callerKey,
            Request: effectiveRequest,
            RequestedAtUtc: now);
        var payload = MessageSerialization.Serialize(command);
        repository.AddOutboxMessage(OutboxMessage.Create(
            organizationId,
            portfolioId,
            aggregateId: job.Id,
            requestId: requestId,
            correlationId: correlationId,
            traceId: traceId,
            traceParent: traceParent,
            traceState: traceState,
            messageType: nameof(RunMonteCarloSimulationCommand),
            routingKey: RabbitMqContracts.RoutingSimulationRunMonteCarlo,
            schemaVersion: MessageSchema.Version,
            payloadJson: payload,
            payloadHash: MessageSerialization.Sha256(payload),
            idempotencyKey: callerKey,
            createdAtUtc: now,
            traceContext: traceContext));
        repository.AddIdempotencyRecord(IdempotencyRecord.Create(
            organizationId,
            storedKey,
            requestHash,
            status: "recorded",
            responseSnapshotJson: MessageSerialization.Serialize(new Dictionary<string, object?> { ["simulationId"] = job.Id }),
            createdAtUtc: now));
        AddAudit(
            "simulation.job.created",
            job,
            actorUserId,
            correlationId,
            traceId,
            context,
            MessageSerialization.Serialize(new Dictionary<string, object?>
            {
                ["simulationId"] = job.Id,
                ["portfolioId"] = portfolioId,
                ["status"] = job.Status,
                ["schemaVersion"] = MessageSchema.Version,
            }));

        await repository.SaveChangesAsync(cancellationToken);
        return CreatedResponse(job, callerKey, idempotencyReplay: false);
    }

    public async Task<SimulationJobStatusResponse> GetStatusAsync(Guid simulationId, CancellationToken cancellationToken = default)
    {
        var (organizationId, _) = await RequirePermissionAsync(PermissionConstants.SimulationRun, cancellationToken);
        var job = await FindAuthorizedJobAsync(simulationId, organizationId, cancellationToken);
        return ToStatus(job);
    }

    public async Task<SimulationJobResultResponse> GetResultAsync(Guid simulationId, CancellationToken cancellationToken = default)
    {
        var (organizationId, _) = await RequirePermissionAsync(PermissionConstants.SimulationRun, cancellationToken);
        var job = await FindAuthorizedJobAsync(simulationId, organizationId, cancellationToken);
        PortfolioRisk.Application.RiskOrchestration.SimulationResult? result = null;
        if (job.Status == SimulationJobStatuses.Completed && !string.IsNullOrWhiteSpace(job.ResultJson))
        {
            result = MessageSerialization.Deserialize<PortfolioRisk.Application.RiskOrchestration.SimulationResult>(job.ResultJson);
        }

        return new SimulationJobResultResponse(
            job.Id,
            job.PortfolioId,
            job.Status,
            result,
            job.FailureCode,
            job.SafeError,
            job.CorrelationId,
            job.TraceId,
            job.RequestId,
            job.CreatedAtUtc,
            job.CompletedAtUtc,
            ResultUrl(job.Id));
    }

    private async Task<SimulationJob> FindAuthorizedJobAsync(Guid simulationId, Guid organizationId, CancellationToken cancellationToken)
    {
        if (simulationId == Guid.Empty) throw new RiskNotFoundException("Simulation not found.");
        var job = await repository.FindAsync(simulationId, organizationId, cancellationToken)
            ?? throw new RiskNotFoundException("Simulation not found.");
        if (job.OrganizationId != organizationId) throw new RiskForbiddenException(errorCode: "cross_tenant_denied");
        return job;
    }

    private async Task<(Guid OrganizationId, Guid ActorUserId)> RequirePermissionAsync(string permission, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated) throw new RiskForbiddenException("Authentication is required.", "unauthenticated");
        if (currentUser.UserId is not { } actorUserId || actorUserId == Guid.Empty) throw new RiskForbiddenException("Verified user identity is required.", "missing_user");
        if (tenantContext.OrganizationId is not { } organizationId || organizationId == Guid.Empty) throw new RiskForbiddenException("Verified organization identity is required.", "missing_tenant");
        if (!await permissionService.HasPermissionAsync(actorUserId, organizationId, permission, cancellationToken)) throw new RiskForbiddenException(errorCode: "permission_denied");
        return (organizationId, actorUserId);
    }

    private void AddAudit(string action, SimulationJob job, Guid actorUserId, string correlationId, string traceId, SimulationJobRequestContext context, string safePayloadJson) =>
        repository.AddAudit(new AuditEvent(
            action,
            nameof(SimulationJob),
            job.Id.ToString(),
            job.OrganizationId,
            actorUserId,
            CorrelationId: correlationId,
            TraceId: traceId,
            IpAddress: SafeOptional(context.IpAddress, 64),
            UserAgent: SafeOptional(context.UserAgent, 512),
            PayloadJson: safePayloadJson,
            OccurredAtUtc: DateTimeOffset.UtcNow));

    private static SimulationJobCreatedResponse CreatedResponse(SimulationJob job, string idempotencyKey, bool idempotencyReplay) =>
        new(
            job.Id,
            job.Id,
            job.PortfolioId,
            job.Status,
            StatusUrl(job.Id),
            ResultUrl(job.Id),
            job.CorrelationId,
            job.TraceId,
            job.RequestId,
            idempotencyKey,
            idempotencyReplay,
            job.CreatedAtUtc,
            job.UpdatedAtUtc);

    private static SimulationJobStatusResponse ToStatus(SimulationJob job) =>
        new(
            job.Id,
            job.PortfolioId,
            job.Status,
            job.CorrelationId,
            job.TraceId,
            job.RequestId,
            job.IdempotencyKey,
            job.AttemptCount,
            job.MaxAttempts,
            job.CreatedAtUtc,
            job.UpdatedAtUtc,
            job.StartedAtUtc,
            job.CompletedAtUtc,
            job.FailureCode,
            job.SafeError,
            StatusUrl(job.Id),
            ResultUrl(job.Id));

    private static string StatusUrl(Guid id) => $"/api/v1/simulations/{id:D}/status";
    private static string ResultUrl(Guid id) => $"/api/v1/simulations/{id:D}";

    private static string NormalizeIdempotencyKey(string? value)
    {
        var key = string.IsNullOrWhiteSpace(value) ? Guid.NewGuid().ToString("N") : value.Trim();
        if (key.Length > 256) throw new RiskValidationException("Idempotency-Key cannot exceed 256 characters.");
        if (key.Any(char.IsControl)) throw new RiskValidationException("Idempotency-Key cannot contain control characters.");
        return key;
    }

    private static string StoredIdempotencyKey(Guid organizationId, Guid portfolioId, string callerKey) =>
        $"simulation.create:{organizationId:D}:{portfolioId:D}:{callerKey}";

    private static string? SafeOptional(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }

    private static void EnsureMatchingIdempotency(SimulationJob job, IdempotencyRecord? record, string requestHash)
    {
        if (record is not null && !string.Equals(record.RequestHash, requestHash, StringComparison.OrdinalIgnoreCase)) throw new SimulationJobConflictException();
        if (!string.Equals(job.InputSnapshotHash, requestHash, StringComparison.OrdinalIgnoreCase)) throw new SimulationJobConflictException();
    }
}
