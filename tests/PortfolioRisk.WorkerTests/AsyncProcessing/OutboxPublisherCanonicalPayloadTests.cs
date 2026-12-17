using System.Text.Json.Nodes;
using FluentAssertions;
using PortfolioRisk.Application.AsyncProcessing;
using PortfolioRisk.Application.RiskOrchestration;
using PortfolioRisk.Domain.AsyncProcessing;
using PortfolioRisk.Worker.AsyncProcessing;
using Xunit;

namespace PortfolioRisk.WorkerTests.AsyncProcessing;

public sealed class OutboxPublisherCanonicalPayloadTests
{
    [Fact]
    public void Jsonb_normalized_Outbox_payload_is_restored_to_canonical_wire_payload_matching_PayloadHash()
    {
        var command = CreateCommand();
        var canonicalPayload = MessageSerialization.Serialize(command);
        var reorderedTopLevel = new JsonObject();
        var parsed = JsonNode.Parse(canonicalPayload)!.AsObject();
        foreach (var property in parsed.Reverse())
        {
            reorderedTopLevel[property.Key] = property.Value?.DeepClone();
        }
        var jsonbStylePayload = reorderedTopLevel.ToJsonString();
        jsonbStylePayload.Should().NotBe(canonicalPayload);

        var outbox = CreateOutbox(nameof(RunMonteCarloSimulationCommand), jsonbStylePayload, MessageSerialization.Sha256(canonicalPayload));
        var envelope = OutboxPublisher.ToEnvelope(outbox);

        envelope.Payload.Should().Be(canonicalPayload);
        MessageSerialization.Sha256(envelope.Payload).Should().Be(outbox.PayloadHash);
        MessageContractValidator.Validate(envelope);
    }

    [Fact]
    public void SimulationCompletedEvent_jsonb_normalized_payload_is_restored_to_canonical_wire_payload_matching_PayloadHash()
    {
        var completed = CreateCompleted();
        var canonicalPayload = MessageSerialization.Serialize(completed);
        var jsonbStylePayload = JsonNode.Parse(canonicalPayload)!.ToJsonString(); // jsonb whitespace normalization; typed re-serialization restores exact `MessageSerialization` bytes
        var outbox = CreateOutbox(nameof(SimulationCompletedEvent), jsonbStylePayload, MessageSerialization.Sha256(canonicalPayload));
        // Reorder top-level to simulate PostgreSQL jsonb ordering; canonical output must not depend on stored order.
        var obj = JsonNode.Parse(jsonbStylePayload)!.AsObject(); var reordered = new JsonObject(); foreach (var p in obj.Reverse()) reordered[p.Key] = p.Value?.DeepClone(); jsonbStylePayload = reordered.ToJsonString();
        outbox = CreateOutbox(nameof(SimulationCompletedEvent), jsonbStylePayload, MessageSerialization.Sha256(canonicalPayload));

        var envelope = OutboxPublisher.ToEnvelope(outbox);

        envelope.Payload.Should().Be(canonicalPayload);
        MessageSerialization.Sha256(envelope.Payload).Should().Be(outbox.PayloadHash);
        MessageContractValidator.Validate(envelope);
    }

    private static RunMonteCarloSimulationCommand CreateCommand() =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "corr", "trace", null, null, "key",
            new SimulationRequest(["AAA"], [1m], NumSimulations: 100, RandomSeed: 0, PortfolioId: Guid.NewGuid()), DateTimeOffset.UtcNow);

    private static SimulationCompletedEvent CreateCompleted() =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "corr", "trace", "key",
            new PortfolioRisk.Application.RiskOrchestration.SimulationResult(100, 30, 100_000, new PercentileResult(95, 96, 98, 100, 102, 104, 105), 1, 1, .4, 101, []), DateTimeOffset.UtcNow);

    private static OutboxMessage CreateOutbox(string messageType, string payloadJson, string payloadHash) =>
        OutboxMessage.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "corr", "trace", null, null,
            messageType,
            messageType == nameof(SimulationCompletedEvent) ? RabbitMqContracts.RoutingSimulationCompleted : RabbitMqContracts.RoutingSimulationRunMonteCarlo,
            MessageSchema.Version, payloadJson, payloadHash, "key", DateTimeOffset.UtcNow);
}
