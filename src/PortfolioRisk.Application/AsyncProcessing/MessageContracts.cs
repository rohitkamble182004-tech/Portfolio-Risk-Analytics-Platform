using PortfolioRisk.Application.RiskOrchestration;

namespace PortfolioRisk.Application.AsyncProcessing;

public static class MessageSchema
{
    public const int Version = 1;
    public const string SerializationVersion = "1";
}

public sealed record MessageEnvelope(
    Guid MessageId,
    string MessageType,
    int SchemaVersion,
    string Payload,
    string Exchange,
    string RoutingKey,
    string CorrelationId,
    string TraceId,
    string? TraceParent,
    string? TraceState,
    Guid OrganizationId,
    Guid? PortfolioId,
    Guid RequestId,
    string IdempotencyKey,
    DateTimeOffset CreatedAtUtc,
    string PayloadHash,
    int RetryCount = 0);

public static class MessageContractValidator
{
    public static void Validate(MessageEnvelope message)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (message.MessageId == Guid.Empty) throw new MessageContractException("messageId is required.");
        if (string.IsNullOrWhiteSpace(message.MessageType)) throw new MessageContractException("messageType is required.");
        if (message.SchemaVersion != MessageSchema.Version) throw new UnsupportedSchemaVersionException(message.MessageType, message.SchemaVersion);
        if (string.IsNullOrWhiteSpace(message.Payload)) throw new MessageContractException("payload is required.");
        if (string.IsNullOrWhiteSpace(message.Exchange)) throw new MessageContractException("exchange is required.");
        if (string.IsNullOrWhiteSpace(message.RoutingKey)) throw new MessageContractException("routingKey is required.");
        if (string.IsNullOrWhiteSpace(message.CorrelationId) || message.CorrelationId.Length > 128) throw new MessageContractException("correlationId is invalid.");
        if (string.IsNullOrWhiteSpace(message.TraceId) || message.TraceId.Length > 128) throw new MessageContractException("traceId is invalid.");
        if (message.OrganizationId == Guid.Empty) throw new MessageContractException("organizationId is required.");
        if (message.RequestId == Guid.Empty) throw new MessageContractException("requestId is required.");
        if (string.IsNullOrWhiteSpace(message.IdempotencyKey) || message.IdempotencyKey.Length > 256) throw new MessageContractException("idempotencyKey is invalid.");
        if (string.IsNullOrWhiteSpace(message.PayloadHash) || message.PayloadHash.Length != 64) throw new MessageContractException("payloadHash must be SHA-256.");
    }
}

public class MessageContractException(string message) : Exception(message);
public sealed class UnsupportedSchemaVersionException(string messageType, int schemaVersion) : MessageContractException($"Unsupported schema version {schemaVersion} for {messageType}.");
public sealed class PoisonMessageException(string message, Exception? innerException = null) : Exception(message, innerException);
public sealed class RetryableMessageException(string message, Exception? innerException = null) : Exception(message, innerException);

public sealed record RunMonteCarloSimulationCommand(
    Guid SimulationJobId,
    Guid OrganizationId,
    Guid PortfolioId,
    Guid RequestId,
    Guid InitiatingUserId,
    string CorrelationId,
    string TraceId,
    string? TraceParent,
    string? TraceState,
    string IdempotencyKey,
    SimulationRequest Request,
    DateTimeOffset RequestedAtUtc,
    int SchemaVersion = MessageSchema.Version,
    string MessageType = nameof(RunMonteCarloSimulationCommand));

public sealed record RecalculatePortfolioRiskCommand(
    Guid OrganizationId,
    Guid PortfolioId,
    Guid RequestId,
    Guid InitiatingUserId,
    string CorrelationId,
    string TraceId,
    string IdempotencyKey,
    string? TraceParent = null,
    string? TraceState = null,
    int SchemaVersion = MessageSchema.Version,
    string MessageType = nameof(RecalculatePortfolioRiskCommand));

public sealed record EvaluateRiskLimitsCommand(
    Guid OrganizationId,
    Guid PortfolioId,
    Guid RequestId,
    Guid InitiatingUserId,
    string CorrelationId,
    string TraceId,
    string IdempotencyKey,
    string? TraceParent = null,
    string? TraceState = null,
    int SchemaVersion = MessageSchema.Version,
    string MessageType = nameof(EvaluateRiskLimitsCommand));

public sealed record GenerateRecommendationCommand(
    Guid OrganizationId,
    Guid PortfolioId,
    Guid RequestId,
    Guid InitiatingUserId,
    string CorrelationId,
    string TraceId,
    string IdempotencyKey,
    string? TraceParent = null,
    string? TraceState = null,
    int SchemaVersion = MessageSchema.Version,
    string MessageType = nameof(GenerateRecommendationCommand));

public sealed record PortfolioChangedEvent(
    Guid OrganizationId,
    Guid PortfolioId,
    Guid RequestId,
    string CorrelationId,
    string TraceId,
    string IdempotencyKey,
    string ChangeType,
    DateTimeOffset OccurredAtUtc,
    string? TraceParent = null,
    string? TraceState = null,
    int SchemaVersion = MessageSchema.Version,
    string MessageType = nameof(PortfolioChangedEvent));

public sealed record HoldingChangedEvent(
    Guid OrganizationId,
    Guid PortfolioId,
    Guid RequestId,
    string CorrelationId,
    string TraceId,
    string IdempotencyKey,
    string ChangeType,
    DateTimeOffset OccurredAtUtc,
    string? TraceParent = null,
    string? TraceState = null,
    int SchemaVersion = MessageSchema.Version,
    string MessageType = nameof(HoldingChangedEvent));

public sealed record RiskCalculationCompletedEvent(
    Guid OrganizationId,
    Guid PortfolioId,
    Guid RequestId,
    string CorrelationId,
    string TraceId,
    string IdempotencyKey,
    Guid RiskCalculationId,
    DateTimeOffset CompletedAtUtc,
    string? TraceParent = null,
    string? TraceState = null,
    int SchemaVersion = MessageSchema.Version,
    string MessageType = nameof(RiskCalculationCompletedEvent));

public sealed record SimulationCompletedEvent(
    Guid SimulationJobId,
    Guid OrganizationId,
    Guid PortfolioId,
    Guid RequestId,
    Guid InitiatingUserId,
    string CorrelationId,
    string TraceId,
    string IdempotencyKey,
    SimulationResult Result,
    DateTimeOffset CompletedAtUtc,
    string? TraceParent = null,
    string? TraceState = null,
    int SchemaVersion = MessageSchema.Version,
    string MessageType = nameof(SimulationCompletedEvent));

public sealed record RiskLimitBreachedEvent(
    Guid OrganizationId,
    Guid PortfolioId,
    Guid RequestId,
    string CorrelationId,
    string TraceId,
    string IdempotencyKey,
    string LimitName,
    DateTimeOffset OccurredAtUtc,
    string? TraceParent = null,
    string? TraceState = null,
    int SchemaVersion = MessageSchema.Version,
    string MessageType = nameof(RiskLimitBreachedEvent),
    Guid RiskLimitId = default,
    Guid BreachId = default,
    Guid RiskHistoryId = default,
    Guid SourceRiskCalculationId = default,
    Guid InitiatingUserId = default,
    string LimitType = "custom",
    string Metric = "custom",
    decimal ActualValue = 0,
    decimal Threshold = 0,
    string ComparisonOperator = "GreaterThan",
    string Severity = "warning",
    string Scope = "portfolio",
    string SafeMessage = "Risk limit breached.",
    string FailureCode = "risk_limit_breached",
    string TraceContext = "{}");

public sealed record RecommendationGeneratedEvent(
    Guid OrganizationId,
    Guid PortfolioId,
    Guid RequestId,
    string CorrelationId,
    string TraceId,
    string IdempotencyKey,
    Guid RecommendationId,
    DateTimeOffset OccurredAtUtc,
    string? TraceParent = null,
    string? TraceState = null,
    int SchemaVersion = MessageSchema.Version,
    string MessageType = nameof(RecommendationGeneratedEvent));
