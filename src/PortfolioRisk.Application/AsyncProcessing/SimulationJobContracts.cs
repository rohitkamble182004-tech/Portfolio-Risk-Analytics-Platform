namespace PortfolioRisk.Application.AsyncProcessing;

public sealed record SimulationJobCreatedResponse(
    Guid SimulationId,
    Guid JobId,
    Guid PortfolioId,
    string Status,
    string StatusUrl,
    string ResultUrl,
    string CorrelationId,
    string TraceId,
    Guid RequestId,
    string IdempotencyKey,
    bool IdempotencyReplay,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public sealed record SimulationJobStatusResponse(
    Guid SimulationId,
    Guid PortfolioId,
    string Status,
    string CorrelationId,
    string TraceId,
    Guid RequestId,
    string IdempotencyKey,
    int AttemptCount,
    int MaxAttempts,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? StartedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    string? FailureCode,
    string? SafeError,
    string StatusUrl,
    string ResultUrl);

public sealed record SimulationJobResultResponse(
    Guid SimulationId,
    Guid PortfolioId,
    string Status,
    PortfolioRisk.Application.RiskOrchestration.SimulationResult? Result,
    string? FailureCode,
    string? SafeError,
    string CorrelationId,
    string TraceId,
    Guid RequestId,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    string ResultUrl);

public sealed record SimulationJobRequestContext(
    string? CorrelationId = null,
    string? TraceId = null,
    string? TraceParent = null,
    string? TraceState = null,
    string? IpAddress = null,
    string? UserAgent = null);

public sealed class SimulationJobConflictException(string message = "Idempotency key was already used with a different request.", string errorCode = "idempotency_conflict") : Exception(message)
{
    public string ErrorCode { get; } = errorCode;
}

public sealed class SimulationJobValidationException(string message) : Exception(message); // not used; RiskValidationException remains legacy validation contract
