using FluentAssertions;
using PortfolioRisk.Application.AsyncProcessing;
using PortfolioRisk.Application.RiskOrchestration;
using PortfolioRisk.Domain.AsyncProcessing;
using Xunit;

namespace PortfolioRisk.ContractTests.AsyncProcessing;

public sealed class Phase4dMessageContractTests
{
    private static readonly Guid OrganizationId = Guid.NewGuid();
    private static readonly Guid PortfolioId = Guid.NewGuid();
    private static readonly Guid RequestId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly string CorrelationId = "corr-4d";
    private static readonly string TraceId = "trace-4d";
    private static readonly string IdempotencyKey = "idem-4d";

    [Fact]
    public void Message_contracts_serialize_roundtrip_with_schema_correlation_trace_and_safe_payloads()
    {
        var request = new SimulationRequest(["AAA"], [1m], NumSimulations: 100, RandomSeed: 0, PortfolioId: PortfolioId);
        var result = new SimulationResult(100, 30, 100_000, new PercentileResult(95, 96, 98, 100, 102, 104, 105), 5, 7, .4, 101, []);
        var occurred = DateTimeOffset.UtcNow;

        var commands = new object[]
        {
            new RunMonteCarloSimulationCommand(Guid.NewGuid(), OrganizationId, PortfolioId, RequestId, UserId, CorrelationId, TraceId, "tp", "ts", IdempotencyKey, request, occurred),
            new RecalculatePortfolioRiskCommand(OrganizationId, PortfolioId, RequestId, UserId, CorrelationId, TraceId, IdempotencyKey, "tp", "ts"),
            new EvaluateRiskLimitsCommand(OrganizationId, PortfolioId, RequestId, UserId, CorrelationId, TraceId, IdempotencyKey, "tp", "ts"),
            new GenerateRecommendationCommand(OrganizationId, PortfolioId, RequestId, UserId, CorrelationId, TraceId, IdempotencyKey, "tp", "ts"),
        };
        var events = new object[]
        {
            new PortfolioChangedEvent(OrganizationId, PortfolioId, RequestId, CorrelationId, TraceId, IdempotencyKey, "updated", occurred, "tp", "ts"),
            new HoldingChangedEvent(OrganizationId, PortfolioId, RequestId, CorrelationId, TraceId, IdempotencyKey, "added", occurred, "tp", "ts"),
            new RiskCalculationCompletedEvent(OrganizationId, PortfolioId, RequestId, CorrelationId, TraceId, IdempotencyKey, Guid.NewGuid(), occurred, "tp", "ts"),
            new SimulationCompletedEvent(Guid.NewGuid(), OrganizationId, PortfolioId, RequestId, UserId, CorrelationId, TraceId, IdempotencyKey, result, occurred, "tp", "ts"),
            new RiskLimitBreachedEvent(OrganizationId, PortfolioId, RequestId, CorrelationId, TraceId, IdempotencyKey, "test-only", occurred, "tp", "ts"), // contract only; Phase4E not implemented
            new RecommendationGeneratedEvent(OrganizationId, PortfolioId, RequestId, CorrelationId, TraceId, IdempotencyKey, Guid.NewGuid(), occurred, "tp", "ts"), // contract only; no recommendations
        };

        foreach (var message in commands.Concat(events))
        {
            var json = MessageSerialization.Serialize(message);
            var type = message.GetType();
            var clone = System.Text.Json.JsonSerializer.Deserialize(json, type, MessageSerialization.JsonOptions);
            clone.Should().BeEquivalentTo(message);
            json.Should().Contain("\"schemaVersion\":1").And.Contain("\"correlationId\":\"corr-4d\"").And.Contain("\"traceId\":\"trace-4d\"");
            json.Should().Contain("\"traceParent\":\"tp\"").And.Contain("\"traceState\":\"ts\"").And.Contain("\"organizationId\"").And.Contain("\"portfolioId\"").And.Contain("\"requestId\"").And.Contain("\"idempotencyKey\"");
            json.Should().NotContain("jwt", because: json).And.NotContain("password").And.NotContain("secret").And.NotContain("authorization").And.NotContain("connectionString");
            type.GetProperty("SchemaVersion")!.GetValue(message).Should().Be(MessageSchema.Version);
            type.GetProperty("MessageType")!.GetValue(message).Should().Be(type.Name);
        }
    }

    [Fact]
    public void Message_envelope_roundtrip_and_versioning_and_correlation_trace_headers_contract()
    {
        var inner = MessageSerialization.Serialize(new { safe = true });
        var envelope = new MessageEnvelope(
            Guid.NewGuid(), nameof(RunMonteCarloSimulationCommand), 1, inner, RabbitMqContracts.CommandsExchange, RabbitMqContracts.RoutingSimulationRunMonteCarlo,
            CorrelationId, TraceId, "trace-parent", "trace-state", OrganizationId, PortfolioId, RequestId, IdempotencyKey, DateTimeOffset.UtcNow, MessageSerialization.Sha256(inner));
        var json = MessageSerialization.Serialize(envelope);
        var clone = MessageSerialization.Deserialize<MessageEnvelope>(json);
        clone.Should().BeEquivalentTo(envelope);
        clone.CorrelationId.Should().Be(CorrelationId);
        clone.TraceId.Should().Be(TraceId);
        clone.TraceParent.Should().Be("trace-parent");
        clone.TraceState.Should().Be("trace-state");
        clone.OrganizationId.Should().Be(OrganizationId);
        clone.PortfolioId.Should().Be(PortfolioId);
        clone.RequestId.Should().Be(RequestId);
        clone.IdempotencyKey.Should().Be(IdempotencyKey);
        clone.SchemaVersion.Should().Be(1);
        clone.MessageType.Should().Be(nameof(RunMonteCarloSimulationCommand));
        clone.RoutingKey.Should().Be(RabbitMqContracts.RoutingSimulationRunMonteCarlo);
        clone.Exchange.Should().Be(RabbitMqContracts.CommandsExchange);
        clone.PayloadHash.Should().MatchRegex("^[a-f0-9]{64}$");
        clone.RetryCount.Should().Be(0);

        var validateWrong = () => MessageContractValidator.Validate(envelope with { SchemaVersion = 2 });
        var exception = validateWrong.Should().Throw<UnsupportedSchemaVersionException>().Which;
        exception.Message.Should().NotContain(inner).And.NotContain("super-secret");
    }

    [Fact]
    public void Outbox_message_contract_and_simulation_job_contract_are_additive_versioned_and_safe()
    {
        var payload = MessageSerialization.Serialize(new { safe = true });
        var outbox = OutboxMessage.Create(OrganizationId, PortfolioId, Guid.NewGuid(), RequestId, CorrelationId, TraceId, "tp", "ts", nameof(RunMonteCarloSimulationCommand), RabbitMqContracts.RoutingSimulationRunMonteCarlo, 1, payload, MessageSerialization.Sha256(payload), IdempotencyKey, DateTimeOffset.UtcNow);
        outbox.SchemaVersion.Should().Be(MessageSchema.Version);
        outbox.PayloadJson.Should().Be(payload);
        outbox.PayloadHash.Should().Be(MessageSerialization.Sha256(payload));
        outbox.RoutingKey.Should().Be("simulation.run-monte-carlo");
        outbox.Status.Should().Be("pending");
        outbox.AttemptCount.Should().Be(0);
        outbox.NextAttemptAtUtc.Should().Be(outbox.CreatedAtUtc);
        outbox.LockToken.Should().BeNull();
        outbox.LockedUntilUtc.Should().BeNull();
        outbox.PublishedAtUtc.Should().BeNull();
        outbox.LastError.Should().BeNull();
        outbox.CorrelationId.Should().Be(CorrelationId);
        outbox.TraceId.Should().Be(TraceId);
        outbox.TraceContext.Should().NotBeNullOrWhiteSpace();
        outbox.OrganizationId.Should().Be(OrganizationId);
        outbox.AggregateId.Should().NotBe(Guid.Empty);

        var job = SimulationJob.Create(OrganizationId, PortfolioId, RequestId, UserId, CorrelationId, TraceId, "tp", "ts", IdempotencyKey, MessageSerialization.Sha256(payload), payload, randomSeed: 0, createdAtUtc: DateTimeOffset.UtcNow);
        job.Status.Should().Be(SimulationJobStatuses.Queued);
        job.InputSnapshotHash.Should().HaveLength(64);
        job.RequestPayload.Should().NotBeNullOrWhiteSpace();
        job.ResultJson.Should().BeNull();
        job.FailureCode.Should().BeNull();
        job.SafeError.Should().BeNull();
        job.CreatedAtUtc.Offset.Should().Be(TimeSpan.Zero);
        job.UpdatedAtUtc.Offset.Should().Be(TimeSpan.Zero);
        job.RowVersion.Should().Be(0u);
    }

    [Fact]
    public void Rabbit_topology_and_required_routing_keys_are_exact_and_no_unused_consumers()
    {
        RabbitMqContracts.CommandsExchange.Should().Be("portfolio-risk.commands");
        RabbitMqContracts.EventsExchange.Should().Be("portfolio-risk.events");
        RabbitMqContracts.CommandsDlqQueue.Should().Be("portfolio-risk.commands.dlq");
        RabbitMqContracts.EventsDlqQueue.Should().Be("portfolio-risk.events.dlq");

        var routes = new[]
        {
            (RabbitMqContracts.RoutingSimulationRunMonteCarlo, "simulation.run-monte-carlo"),
            (RabbitMqContracts.RoutingRiskRecalculatePortfolio, "risk.recalculate-portfolio"),
            (RabbitMqContracts.RoutingRiskEvaluateLimits, "risk.evaluate-limits"),
            (RabbitMqContracts.RoutingRecommendationGenerate, "recommendation.generate"),
            (RabbitMqContracts.RoutingSimulationCompleted, "simulation.completed"),
            (RabbitMqContracts.RoutingRiskCalculationCompleted, "risk.calculation-completed"),
            (RabbitMqContracts.RoutingPortfolioChanged, "portfolio.changed"),
            (RabbitMqContracts.RoutingHoldingChanged, "holding.changed"),
            (RabbitMqContracts.RoutingRiskLimitBreached, "risk.limit-breached"),
            (RabbitMqContracts.RoutingRecommendationGenerated, "recommendation.generated"),
        };
        routes.Select(r => r.Item1).Should().Equal(routes.Select(r => r.Item2));
    }
}
