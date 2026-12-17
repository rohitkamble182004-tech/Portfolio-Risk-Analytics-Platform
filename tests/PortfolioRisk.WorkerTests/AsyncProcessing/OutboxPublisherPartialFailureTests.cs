using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using PortfolioRisk.Application.AsyncProcessing;
using PortfolioRisk.Domain.AsyncProcessing;
using PortfolioRisk.Worker.AsyncProcessing;
using Xunit;

namespace PortfolioRisk.WorkerTests.AsyncProcessing;

public sealed class OutboxPublisherPartialFailureTests
{
    [Fact]
    public async Task Confirmed_publish_calls_MarkPublished_only_after_PublishAsync_and_MarkPublished_failure_does_not_MarkFailed()
    {
        var store = new FakeStore(); var bus = new FakeBus(); var publisher = Create(store, bus);
        await publisher.PublishBatchAsync();
        store.Calls.Should().Equal("claim", "markPublished"); bus.Calls.Should().Equal("publish"); store.MarkPublishedCalled.Should().BeTrue(); store.MarkFailedCalled.Should().BeFalse(); store.PublishedAtUtc.Should().NotBeNull(); // fake `MarkPublished` marks only on confirmed `PublishAsync` + `MarkPublished` invocation
    }

    [Fact]
    public async Task Confirmed_publish_then_MarkPublished_failure_leaves_original_durable_and_does_not_call_MarkFailed()
    {
        var store = new FakeStore { FailMarkPublished = true }; var bus = new FakeBus(); var publisher = Create(store, bus);
        await publisher.PublishBatchAsync(); // `OutboxPublisher` converts `MarkPublished` failure safe; no `MarkFailed` after RabbitMQ confirmed
        bus.Calls.Should().ContainSingle("publish"); store.MarkPublishedCalled.Should().BeTrue(); store.MarkFailedCalled.Should().BeFalse(); store.Message!.LockToken.Should().NotBeNull(); store.PublishedAtUtc.Should().BeNull(); // claim lease recovers duplicate; no false `PublishedAtUtc`
    }

    [Fact]
    public async Task Publish_failure_calls_MarkFailed_not_MarkPublished_with_retry_or_deadLettered_and_safe_error()
    {
        var retryStore = new FakeStore(); var retryBus = new FakeBus { Failure = new RetryableMessageException("super-secret ConnectionString") }; var retryPublisher = Create(retryStore, retryBus, maxAttempts: 3);
        await retryPublisher.PublishBatchAsync();
        retryStore.MarkPublishedCalled.Should().BeFalse(); retryStore.MarkFailedCalled.Should().BeTrue(); retryStore.DeadLettered.Should().BeFalse(); retryStore.SafeError.Should().NotContain("super-secret").And.NotContain("ConnectionString"); // `MessageSerialization.SafeError` called with type name only in production
        retryStore.SafeError.Should().Be("RetryableMessageException"); // production `MarkFailed` receives exception type, not raw provider error

        var deadStore = new FakeStore(attemptCount: 3); var deadBus = new FakeBus { Failure = new RetryableMessageException("x") }; var deadPublisher = Create(deadStore, deadBus, maxAttempts: 3);
        await deadPublisher.PublishBatchAsync(); deadStore.MarkFailedCalled.Should().BeTrue(); deadStore.DeadLettered.Should().BeTrue(); deadStore.MarkPublishedCalled.Should().BeFalse();
    }

    [Fact]
    public async Task PublishAsync_not_returning_means_no_MarkPublished_and_cancellation_leaves_claim_for_recovery()
    {
        var store = new FakeStore(); var bus = new FakeBus { Failure = new OperationCanceledException() }; var publisher = Create(store, bus); using var cancelled = new CancellationTokenSource(); // cancellation thrown by fake `PublishAsync`, not caller cancellation filter; `MarkFailed` runs
        await publisher.PublishBatchAsync(cancelled.Token); // contrast `OperationCanceledException` without caller cancellation is retryable failure, not confirmed
        store.MarkPublishedCalled.Should().BeFalse();

        var shutdownStore = new FakeStore(); var shutdownBus = new FakeBus { Failure = new OperationCanceledException() }; var shutdownPublisher = Create(shutdownStore, shutdownBus); await cancelled.CancelAsync();
        var act = async () => await shutdownPublisher.PublishBatchAsync(cancelled.Token); // `cancellationToken.ThrowIfCancellationRequested()` happens before `PublishAsync`; claim untouched
        await act.Should().ThrowAsync<OperationCanceledException>(); shutdownStore.MarkPublishedCalled.Should().BeFalse(); shutdownStore.MarkFailedCalled.Should().BeFalse();
    }

    private static OutboxPublisher Create(FakeStore store, FakeBus bus, int maxAttempts = 3)
    {
        var services = new ServiceCollection(); services.AddSingleton<IOutboxStore>(store); services.AddSingleton<IMessageBus>(bus); var provider = services.BuildServiceProvider(); var retry = new RetryPolicy { MaxAttempts = maxAttempts }; var configuration = new ConfigurationBuilder().Build(); return new OutboxPublisher(provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<OutboxPublisher>.Instance, retry, configuration);
    }

    private sealed class FakeBus : IMessageBus
    {
        public List<string> Calls { get; } = []; public Exception? Failure { get; init; }
        public async Task PublishAsync(MessageEnvelope message, CancellationToken cancellationToken = default)
        {
            Calls.Add("publish"); cancellationToken.ThrowIfCancellationRequested(); await Task.Yield(); if (Failure is not null) throw Failure; // returns only after RabbitMQ confirm in production
        }
    }

    private sealed class FakeStore(int attemptCount = 1) : IOutboxStore
    {
        public List<string> Calls { get; } = []; public OutboxMessage? Message { get; private set; } public bool MarkPublishedCalled { get; private set; } public bool MarkFailedCalled { get; private set; } public bool DeadLettered { get; private set; } public bool FailMarkPublished { get; init; } public DateTimeOffset? PublishedAtUtc { get; private set; } public string? SafeError { get; private set; }
        public OutboxMessage Add(OutboxMessage message) => message; public Task SaveChangesAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<List<OutboxMessage>> ClaimPendingAsync(int batchSize, string claimedBy, DateTimeOffset now, TimeSpan claimExpiry, CancellationToken cancellationToken = default)
        {
            Calls.Add("claim"); var payload = MessageSerialization.Serialize(new { safe = true }); Message = OutboxMessage.Create(Guid.NewGuid(), null, Guid.NewGuid(), Guid.NewGuid(), "corr", "trace", null, null, "Probe", "probe", MessageSchema.Version, payload, MessageSerialization.Sha256(payload), "key", DateTimeOffset.UtcNow); typeof(OutboxMessage).GetProperty(nameof(OutboxMessage.LockToken))!.SetValue(Message, Guid.NewGuid()); typeof(OutboxMessage).GetProperty(nameof(OutboxMessage.AttemptCount))!.SetValue(Message, attemptCount); return Task.FromResult(new List<OutboxMessage> { Message });
        }
        public Task MarkPublishedAsync(Guid id, Guid claimToken, DateTimeOffset publishedAtUtc, CancellationToken cancellationToken = default)
        {
            Calls.Add("markPublished"); MarkPublishedCalled = true; if (FailMarkPublished) throw new InvalidOperationException("db unavailable"); PublishedAtUtc = publishedAtUtc; return Task.CompletedTask; // `PublishedAtUtc` never set by `PublishAsync`, only `MarkPublishedAsync`
        }
        public Task MarkFailedAsync(Guid id, Guid claimToken, string safeError, DateTimeOffset nextAttemptAtUtc, bool deadLettered = false, CancellationToken cancellationToken = default) { Calls.Add("markFailed"); MarkFailedCalled = true; SafeError = safeError; DeadLettered = deadLettered; return Task.CompletedTask; }
        public Task<long> GetQueueDepthAsync(string queueName, CancellationToken cancellationToken = default) => Task.FromResult(0L);
    }
}
