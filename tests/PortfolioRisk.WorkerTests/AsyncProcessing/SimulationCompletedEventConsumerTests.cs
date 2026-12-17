using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using PortfolioRisk.Application.AsyncProcessing;
using PortfolioRisk.Domain;
using PortfolioRisk.Domain.AsyncProcessing;
using PortfolioRisk.Domain.Identity;
using PortfolioRisk.Worker.AsyncProcessing;
using Xunit;

namespace PortfolioRisk.WorkerTests.AsyncProcessing;

public sealed class SimulationCompletedEventConsumerTests(WorkerPostgresFixture fixture) : IClassFixture<WorkerPostgresFixture>
{
    [Fact]
    public void Topology_completion_queue_bound_to_simulation_completed_and_durable_dlx()
    {
        RabbitMqContracts.SimulationCompletedQueue.Should().Be("portfolio-risk.simulation-completed");
        RabbitMqContracts.RoutingSimulationCompleted.Should().Be("simulation.completed");
        RabbitMqContracts.EventsExchange.Should().Be("portfolio-risk.events");
        RabbitMqContracts.EventsDlqExchange.Should().Be("portfolio-risk.events.dlx");
        SimulationCompletedEventConsumer.ConsumerIdempotencyKey(Guid.NewGuid(), Guid.NewGuid()).Should().Contain("simulation.completed.observed:");
        MessageSchema.Version.Should().Be(1);
    }

    [Fact]
    public async Task Consumer_records_receipt_idempotently_and_duplicate_redelivery_creates_no_second_records()
    {
        var harness = await CreateHarnessAsync();
        var envelope = harness.Envelope;
        var consumerKey = SimulationCompletedEventConsumer.ConsumerIdempotencyKey(harness.Job.Id, envelope.MessageId);

        await harness.Consumer.ProcessMessageAsync(envelope);
        await harness.Consumer.ProcessMessageAsync(envelope); // duplicate redelivery
        await harness.Consumer.ProcessMessageAsync(envelope); // repeated duplicate

        await using var db = fixture.CreateContext(harness.Job.OrganizationId);
        var idempotency = await db.IdempotencyRecords.CountAsync(i => i.OrganizationId == harness.Job.OrganizationId && i.Key == consumerKey);
        var audit = await db.AuditLogs.CountAsync(a => a.OrganizationId == harness.Job.OrganizationId && a.Action == "simulation.completed.observed" && a.EntityId == harness.Job.Id.ToString());
        var riskCalculations = await db.RiskCalculations.CountAsync(c => c.OrganizationId == harness.Job.OrganizationId && c.Id == harness.Job.Id);
        var simulationResults = await db.SimulationResults.CountAsync(s => s.OrganizationId == harness.Job.OrganizationId && s.RiskCalculationId == harness.Job.Id);
        var riskHistory = await db.RiskHistory.CountAsync(h => h.OrganizationId == harness.Job.OrganizationId && h.SourceRiskCalculationId == harness.Job.Id);
        var riskLimitBreaches = await db.RiskLimitBreaches.CountAsync(b => b.OrganizationId == harness.Job.OrganizationId && b.SourceRiskCalculationId == harness.Job.Id);

        idempotency.Should().Be(1);
        audit.Should().Be(1); // no duplicate `simulation.completed.observed`
        riskCalculations.Should().Be(0); // receipt consumer did not run analytics; no extra `RiskCalculation`
        simulationResults.Should().Be(0); // receipt consumer did not run analytics; no extra `SimulationResult`
        riskHistory.Should().Be(0); // no duplicate `RiskHistory` created by receipt; pipeline checked live
        riskLimitBreaches.Should().Be(0); // no duplicate `RiskLimitBreach` created
    }

    [Fact]
    public async Task Consumer_rejects_poison_schema_hash_mismatch_and_untrusted_lineage_as_non_retryable_poison()
    {
        var harness = await CreateHarnessAsync();

        await FluentActions.Awaiting(() => harness.Consumer.ProcessMessageAsync(harness.Envelope with { PayloadHash = new string('0', 64) })).Should().ThrowAsync<PoisonMessageException>();
        await FluentActions.Awaiting(() => harness.Consumer.ProcessMessageAsync(harness.Envelope with { SchemaVersion = 99 })).Should().ThrowAsync<UnsupportedSchemaVersionException>();
        await FluentActions.Awaiting(() => harness.Consumer.ProcessMessageAsync(harness.Envelope with { MessageType = "OtherEvent" })).Should().ThrowAsync<PoisonMessageException>();

        await FluentActions.Awaiting(() => harness.Consumer.ProcessMessageAsync(Rebuild(harness.Envelope, evt => evt with { CorrelationId = "tampered" }))).Should().ThrowAsync<PoisonMessageException>();
        await FluentActions.Awaiting(() => harness.Consumer.ProcessMessageAsync(Rebuild(harness.Envelope, evt => evt with { OrganizationId = Guid.NewGuid() }))).Should().ThrowAsync<PoisonMessageException>();
    }

    [Fact]
    public async Task Consumer_retryable_failures_map_to_retry_and_poison_failures_to_DLQ_with_bounded_backoff_contract()
    {
        var harness = await CreateHarnessAsync();

        var retryPolicy = new RetryPolicy { MaxAttempts = 3, InitialDelayMilliseconds = 500, BackoffMultiplier = 2 };
        retryPolicy.GetDelay(1).TotalMilliseconds.Should().Be(500);
        retryPolicy.GetDelay(2).TotalMilliseconds.Should().Be(1000);
        retryPolicy.GetDelay(3).TotalMilliseconds.Should().Be(2000);
        retryPolicy.ShouldRetry(1, retryable: true).Should().BeTrue();
        retryPolicy.ShouldRetry(2, retryable: true).Should().BeTrue();
        retryPolicy.ShouldRetry(3, retryable: true).Should().BeFalse(); // DLQ after max attempts

        RetryPolicy.IsRetryable(new InvalidOperationException()).Should().BeTrue(); // transient `_ => true`
        RetryPolicy.IsRetryable(new RetryableMessageException("x")).Should().BeTrue(); // consumer retryable output for bus
        RetryPolicy.IsRetryable(new PoisonMessageException("x")).Should().BeFalse(); // poison DLQ
        RetryPolicy.IsRetryable(new UnsupportedSchemaVersionException("x", 99)).Should().BeFalse();
        RetryPolicy.IsRetryable(new MessageContractException("x")).Should().BeFalse();

        // Consumer itself wraps retryable processing failure as `RetryableMessageException`, poison as `PoisonMessageException`.
        var consumer = new SimulationCompletedEventConsumer(harness.ScopeFactory, Substitute.For<IMessageConsumer>(), retryPolicy, harness.Configuration, NullLogger<SimulationCompletedEventConsumer>.Instance);
        consumer.RetryPolicy.MaxAttempts.Should().Be(3);
    }

    private static MessageEnvelope Rebuild(MessageEnvelope envelope, Func<SimulationCompletedEvent, SimulationCompletedEvent> mutate)
    {
        var evt = MessageSerialization.Deserialize<SimulationCompletedEvent>(envelope.Payload);
        var changed = mutate(evt);
        var payload = MessageSerialization.Serialize(changed);
        return envelope with
        {
            Payload = payload,
            PayloadHash = MessageSerialization.Sha256(payload),
            OrganizationId = changed.OrganizationId,
            PortfolioId = changed.PortfolioId,
            RequestId = changed.RequestId,
            CorrelationId = changed.CorrelationId,
            TraceId = changed.TraceId,
            TraceParent = changed.TraceParent,
            TraceState = changed.TraceState,
            IdempotencyKey = changed.IdempotencyKey,
        };
    }

    private async Task<Harness> CreateHarnessAsync()
    {
        var orgId = Guid.NewGuid(); var requestId = Guid.NewGuid(); var userId = Guid.NewGuid();
        await using var db = fixture.CreateContext(orgId);
        var now = DateTimeOffset.UtcNow;
        var email = $"phase4h-{Guid.NewGuid():N}@example.com";
        db.Organizations.Add(new Organization(orgId, "Phase4H", "phase4h-" + Guid.NewGuid().ToString("N")[..12], true, now));
        db.Users.Add(new User(userId, email, email.ToUpperInvariant(), "x", true, true, now, Guid.NewGuid().ToString("N")));
        var portfolio = Portfolio.Create(orgId, "Phase4H", null, "USD", null, now); db.Portfolios.Add(portfolio);
        await db.SaveChangesAsync();

        var createdAt = DateTimeOffset.UtcNow;
        var job = SimulationJob.Create(orgId, portfolio.Id, requestId, userId, "phase4h-correlation", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", null, null, "phase4h-idem", new string('a', 64), "{}", 0, createdAt, id: Guid.NewGuid());
        db.SimulationJobs.Add(job);
        job.MarkCompleted(MessageSerialization.Serialize(new { ok = true }), "engine-1", "calc-1", createdAt.AddSeconds(1));
        await db.SaveChangesAsync();

        var completed = new SimulationCompletedEvent(
            job.Id, job.OrganizationId, job.PortfolioId, job.RequestId, job.InitiatingUserId,
            job.CorrelationId, job.TraceId, job.IdempotencyKey,
            new PortfolioRisk.Application.RiskOrchestration.SimulationResult(
                NumSimulations: 100, TimeHorizon: 30, InitialValue: 10000,
                FinalValues: new PortfolioRisk.Application.RiskOrchestration.PercentileResult(8000,8500,9000,10000,11000,11500,12000),
                VarDollar: 1200, CvarDollar: 1500, ProbabilityOfLoss: 0.4, ExpectedFinalValue: 10500, PathsSample: null),
            createdAt.AddSeconds(1), job.TraceParent, job.TraceState);

        var payload = MessageSerialization.Serialize(completed);
        var envelope = new MessageEnvelope(
            Guid.NewGuid(), nameof(SimulationCompletedEvent), MessageSchema.Version, payload,
            RabbitMqContracts.EventsExchange, RabbitMqContracts.RoutingSimulationCompleted,
            completed.CorrelationId, completed.TraceId, completed.TraceParent, completed.TraceState,
            completed.OrganizationId, completed.PortfolioId, completed.RequestId, completed.IdempotencyKey,
            createdAt.AddSeconds(1), MessageSerialization.Sha256(payload));

        var services = new ServiceCollection().BuildServiceProvider();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:PortfolioRisk"] = fixture.ConnectionString }).Build();
        var consumer = new SimulationCompletedEventConsumer(services.GetRequiredService<IServiceScopeFactory>(), Substitute.For<IMessageConsumer>(), new RetryPolicy(), configuration, NullLogger<SimulationCompletedEventConsumer>.Instance);
        return new Harness(consumer, envelope, job, services.GetRequiredService<IServiceScopeFactory>(), configuration);
    }

    private sealed record Harness(SimulationCompletedEventConsumer Consumer, MessageEnvelope Envelope, SimulationJob Job, IServiceScopeFactory ScopeFactory, IConfiguration Configuration);
}