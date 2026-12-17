using FluentAssertions;
using PortfolioRisk.Application.AsyncProcessing;
using PortfolioRisk.Application.RiskOrchestration;
using PortfolioRisk.Domain.AsyncProcessing;
using Xunit;

namespace PortfolioRisk.Application.Tests.AsyncProcessing;

public sealed class MessageContractsTests
{
    [Fact]
    public void Retry_policy_is_bounded_backoff_and_poison_vs_transient_classification()
    {
        var policy = new RetryPolicy { MaxAttempts = 3, InitialDelayMilliseconds = 100, MaxDelayMilliseconds = 1_000, BackoffMultiplier = 2 };
        policy.GetDelay(1).Should().Be(TimeSpan.FromMilliseconds(100));
        policy.GetDelay(2).Should().Be(TimeSpan.FromMilliseconds(200));
        policy.GetDelay(3).Should().Be(TimeSpan.FromMilliseconds(400));
        policy.GetDelay(100).Should().Be(TimeSpan.FromSeconds(1));
        policy.ShouldRetry(1, retryable: true).Should().BeTrue();
        policy.ShouldRetry(2, retryable: true).Should().BeTrue();
        policy.ShouldRetry(3, retryable: true).Should().BeFalse(); // attempts + retries bounded
        policy.ShouldRetry(1, retryable: false).Should().BeFalse();

        RetryPolicy.IsRetryable(new RiskValidationException("bad")).Should().BeFalse(); // poison validation
        RetryPolicy.IsRetryable(new RiskInsufficientDataException("empty")).Should().BeFalse();
        RetryPolicy.IsRetryable(new RiskNotFoundException()).Should().BeFalse();
        RetryPolicy.IsRetryable(new RiskForbiddenException()).Should().BeFalse();
        RetryPolicy.IsRetryable(new PoisonMessageException("poison")).Should().BeFalse();
        RetryPolicy.IsRetryable(new UnsupportedSchemaVersionException("x", 99)).Should().BeFalse();
        RetryPolicy.IsRetryable(new MessageContractException("bad")).Should().BeFalse();
        RetryPolicy.IsRetryable(new RiskCalculationFailedException("transient", "engine_unavailable")).Should().BeTrue();
        RetryPolicy.IsRetryable(new RiskCalculationFailedException("bad", "validation_error")).Should().BeFalse();
        RetryPolicy.IsRetryable(new RiskCalculationFailedException("insufficient", "insufficient_data")).Should().BeFalse();
        RetryPolicy.IsRetryable(new TimeoutException()).Should().BeTrue();
    }

    [Fact]
    public void Outbox_message_domain_safe_status_safe_error_and_schema()
    {
        var message = OutboxMessage.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "corr", "trace", "tp", "ts", "RunMonteCarloSimulationCommand", "simulation.run-monte-carlo", 1, "{}", new string('a', 64), "key", DateTimeOffset.UtcNow);
        message.Status.Should().Be(OutboxMessageStatuses.Pending);
        message.SchemaVersion.Should().Be(MessageSchema.Version);
        message.AttemptCount.Should().Be(0);
        message.NextAttemptAtUtc.Offset.Should().Be(TimeSpan.Zero);
        message.CreatedAtUtc.Offset.Should().Be(TimeSpan.Zero);
        message.UpdatedAtUtc.Offset.Should().Be(TimeSpan.Zero);
        message.PayloadJson.Should().Be("{}");
        message.PayloadHash.Should().HaveLength(64);
        message.LockToken.Should().BeNull();
        message.PublishedAtUtc.Should().BeNull();
        message.LastError.Should().BeNull();

        OutboxMessage.SafeError("ConnectionString=super-secret password JWT token").Should().NotContain("super-secret").And.NotContain("ConnectionString");
        OutboxMessage.SafeError("").Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void SimulationJob_domain_safe_failure_completed_result_and_status()
    {
        var job = SimulationJob.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "c", "t", null, null, "key", new string('a', 64), "{}", randomSeed: 0, DateTimeOffset.UtcNow);
        job.Status.Should().Be(SimulationJobStatuses.Queued);
        job.RandomSeed.Should().Be(0); // seed zero explicit
        job.SimulationModel.Should().Be("CORRELATED_ARITHMETIC_NORMAL_V1");
        job.CalculationVersion.Should().Be("legacy-python-1");
        job.RowVersion.Should().Be(0u);
        job.InputSnapshotHash.Should().NotBeNullOrWhiteSpace();
        job.RequestPayload.Should().NotBeNullOrWhiteSpace();
        job.TraceContext.Should().NotBeNullOrWhiteSpace();
        job.CreatedAtUtc.Offset.Should().Be(TimeSpan.Zero);
        job.UpdatedAtUtc.Offset.Should().Be(TimeSpan.Zero);

        var valid = new SimulationResult(1, 1, 100, new PercentileResult(95, 96, 98, 100, 102, 104, 105), 1, 1, 0, 100, []);
        var resultJson = MessageSerialization.Serialize(valid);
        job.MarkCompleted(resultJson, "1.0.0-phase2", "legacy-python-1", DateTimeOffset.UtcNow, actualRandomSeed: 123); // generated + recorded actual seed; requested `RandomSeed=0` doesn't coerce/falsify
        job.Status.Should().Be(SimulationJobStatuses.Completed);
        job.ResultJson.Should().Contain("finalValues");
        job.FailureCode.Should().BeNull();
        job.SafeError.Should().BeNull();
        job.CompletedAtUtc.Should().NotBeNull();
        job.RandomSeed.Should().Be(123);

        var explicitZero = SimulationJob.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "c", "t", null, null, "zero", new string('a', 64), "{}", randomSeed: 0, DateTimeOffset.UtcNow);
        explicitZero.MarkCompleted(resultJson, "1.0.0-phase2", "legacy-python-1", DateTimeOffset.UtcNow, actualRandomSeed: 0);
        explicitZero.RandomSeed.Should().Be(0); // explicit seed zero valid; not converted to null / generated

        var failed = SimulationJob.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "c", "t", null, null, "key2", new string('b', 64), "{}", null, DateTimeOffset.UtcNow);
        failed.MarkFailed("validation_error", "ConnectionString=super-secret password JWT token", DateTimeOffset.UtcNow); // safe truncate + secret filtering
        failed.Status.Should().Be(SimulationJobStatuses.Failed);
        failed.SafeError.Should().NotContain("super-secret").And.NotContain("ConnectionString").And.NotContain("JWT");
        failed.SafeError.Should().NotBeNullOrWhiteSpace();
    }
}
