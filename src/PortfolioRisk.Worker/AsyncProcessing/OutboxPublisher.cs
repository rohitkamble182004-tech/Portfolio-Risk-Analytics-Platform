using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PortfolioRisk.Application.AsyncProcessing;
using PortfolioRisk.Application.RiskManagement;
using PortfolioRisk.Domain.AsyncProcessing;
using PortfolioRisk.Infrastructure.AsyncProcessing;

namespace PortfolioRisk.Worker.AsyncProcessing;

public sealed class OutboxPublisher : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<OutboxPublisher> _logger;
    private readonly RetryPolicy _retryPolicy;
    private readonly IConfiguration _configuration;
    private static readonly Meter Meter = new(RabbitMqMessageBus.MeterName);
    private static readonly Counter<long> Retries = Meter.CreateCounter<long>("portfolio_risk_outbox_retries_total");
    private static readonly Counter<long> Failures = Meter.CreateCounter<long>("portfolio_risk_outbox_failures_total");
    private readonly ObservableGauge<long> _queueDepth;
    private readonly int _batchSize;
    private readonly int _pollIntervalMilliseconds;
    private readonly int _claimExpirySeconds;
    private readonly string _claimedBy;
    private long _observedQueueDepth;

    public bool IsHealthy { get; private set; }
    public DateTimeOffset? LastSuccessfulPollAtUtc { get; private set; }

    public OutboxPublisher(IServiceScopeFactory scopeFactory, ILogger<OutboxPublisher> logger, RetryPolicy retryPolicy, IConfiguration configuration)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _retryPolicy = retryPolicy;
        _configuration = configuration;
        _batchSize = Math.Clamp(ReadInt(configuration, "Outbox:BatchSize", 20), 1, 100);
        _pollIntervalMilliseconds = Math.Max(50, ReadInt(configuration, "Outbox:PollIntervalMilliseconds", 500));
        _claimExpirySeconds = Math.Max(5, ReadInt(configuration, "Outbox:ClaimExpirySeconds", 30));
        _claimedBy = SafeName(configuration["Outbox:ClaimedBy"] ?? Environment.MachineName);
        _queueDepth = Meter.CreateObservableGauge(RabbitMqMessageBus.QueueDepthMetric, () => _observedQueueDepth);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var processed = await PublishBatchAsync(stoppingToken);
                if (processed == 0) await Task.Delay(_pollIntervalMilliseconds, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception exception)
            {
                IsHealthy = false;
                Failures.Add(1, new TagList { { "operation", "poll" }, { "reason", exception.GetType().Name } });
                LogSafe("outbox_poll_failed", exception);
                try { await Task.Delay(TimeSpan.FromMilliseconds(_pollIntervalMilliseconds * 2), stoppingToken); } catch (OperationCanceledException) { break; }
            }
        }
    }

    public async Task<int> PublishBatchAsync(CancellationToken cancellationToken = default)
    {
        IsHealthy = false;
        using var scope = _scopeFactory.CreateScope();
        var outbox = scope.ServiceProvider.GetRequiredService<IOutboxStore>();
        var messageBus = scope.ServiceProvider.GetRequiredService<IMessageBus>();
        var now = DateTimeOffset.UtcNow;
        var messages = await outbox.ClaimPendingAsync(_batchSize, _claimedBy, now, TimeSpan.FromSeconds(_claimExpirySeconds), cancellationToken);
        _observedQueueDepth = await outbox.GetQueueDepthAsync(RabbitMqContracts.SimulationQueue, cancellationToken); // DB pending outbox depth; safe fallback on error by caller
        IsHealthy = true; LastSuccessfulPollAtUtc = DateTimeOffset.UtcNow; RiskMonitoringMetrics.Shared.SetOutboxPending(_observedQueueDepth);

        // Phase4H queue-depth gauges. Safe `key_type` only; no cache-key, payload, tenant, portfolio, or user in tag.
        // `GetQueueDepthAsync` (outbox impl) returns DB pending outbox count; RabbitMQ per-queue `GetQueueDepthAsync` used here for work queues + DLQs.
        if (messageBus is PortfolioRisk.Infrastructure.AsyncProcessing.RabbitMqMessageBus rabbitMqBus)
        {
            try
            {
                var depths = new Dictionary<string, long>();
                async Task<long> SafeDepth(string queue) { try { return Math.Max(0, await rabbitMqBus.GetQueueDepthAsync(queue, cancellationToken)); } catch { return 0; } }
                depths["simulation"] = await SafeDepth(RabbitMqContracts.SimulationQueue);
                depths["simulation_completed"] = await SafeDepth(RabbitMqContracts.SimulationCompletedQueue);
                depths["risk_limit"] = await SafeDepth(RabbitMqContracts.RiskLimitQueue);
                depths["commands_dlq"] = await SafeDepth(RabbitMqContracts.CommandsDlqQueue);
                depths["events_dlq"] = await SafeDepth(RabbitMqContracts.EventsDlqQueue);
                RiskMonitoringMetrics.Shared.SetRabbitMqQueueDepths(depths);
            }
            catch { /* observability must not block output */ }
        }

        foreach (var message in messages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (message.LockToken is not { } lockToken) continue; // claim invariant; no publish without durable claim token

            var rabbitMqConfirmed = false;
            try
            {
                var envelope = ToEnvelope(message);
                await messageBus.PublishAsync(envelope, cancellationToken);
                rabbitMqConfirmed = true;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // Leave claim + message durable; claim lease expiry + consumer idempotency protect restart; no silent drop.
                throw;
            }
            catch (Exception exception)
            {
                Failures.Add(1, new TagList { { "operation", "publish" }, { "reason", exception.GetType().Name } });
                LogSafe("outbox_message_failed", exception);

                // Bounded + backoff; max attempts leaves DeadLettered durable for inspection. Nothing is silently dropped.
                var retryable = RetryPolicy.IsRetryable(exception) || exception is RetryableMessageException;
                var shouldRetry = _retryPolicy.ShouldRetry(message.AttemptCount, retryable);
                var retryAt = DateTimeOffset.UtcNow + _retryPolicy.GetDelay(Math.Max(1, message.AttemptCount));
                if (shouldRetry) Retries.Add(1, new TagList { { "message_type", message.MessageType } });
                try
                {
                    await outbox.MarkFailedAsync(
                        message.Id,
                        lockToken,
                        MessageSerialization.SafeError(exception.GetType().Name, "Message publishing failed."), // type only; raw provider/secret detail never logged/persisted
                        retryAt,
                        deadLettered: !shouldRetry,
                        cancellationToken);
                }
                catch (Exception markException)
                {
                    // Claim lease can recover; no `MarkPublished` was called. Safe log + durable original remains.
                    LogSafe("outbox_mark_failed_failed", markException);
                }
            }

            if (!rabbitMqConfirmed) continue;

            try
            {
                await outbox.MarkPublishedAsync(message.Id, lockToken, DateTimeOffset.UtcNow, cancellationToken);
                // Phase4H safe aggregate publish-lag gauge; no tenant/portfolio/user/payload tag.
                RiskMonitoringMetrics.Shared.SetOutboxPublishLagMs((DateTimeOffset.UtcNow - message.CreatedAtUtc.ToUniversalTime()).TotalMilliseconds);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // Confirmed delivery remains durable; reclaim + duplicate delivery are safe. No `MarkFailed`.
                throw;
            }
            catch (Exception exception)
            {
                // Never call `MarkFailed` after confirmed publishing. Lease expiry + consumer idempotency recover partial failure.
                Failures.Add(1, new TagList { { "operation", "mark_published" }, { "reason", exception.GetType().Name } });
                LogSafe("outbox_mark_published_failed", exception); // original remains durable; no `MarkPublished` silently claimed
            }
        }

        return messages.Count;
    }

    public static MessageEnvelope ToEnvelope(OutboxMessage message)
    {
        var exchange = message.MessageType.EndsWith("Event", StringComparison.Ordinal)
            ? RabbitMqContracts.EventsExchange
            : RabbitMqContracts.CommandsExchange;
        return new MessageEnvelope(
            message.Id,
            message.MessageType,
            message.SchemaVersion,
            CanonicalPayload(message),
            exchange,
            message.RoutingKey,
            message.CorrelationId,
            message.TraceId,
            message.TraceParent,
            message.TraceState,
            message.OrganizationId,
            message.PortfolioId,
            message.RequestId,
            message.IdempotencyKey,
            message.CreatedAtUtc,
            message.PayloadHash,
            RetryCount: 0);
    }

    private static string CanonicalPayload(OutboxMessage message)
    {
        // PostgreSQL jsonb normalizes object key order/whitespace. Re-emit canonical `MessageSerialization`
        // bytes so `PayloadHash`, producer payload, consumer verification, and wire payload remain identical.
        return message.MessageType switch
        {
            nameof(RunMonteCarloSimulationCommand) => MessageSerialization.Serialize(MessageSerialization.Deserialize<RunMonteCarloSimulationCommand>(message.PayloadJson)),
            nameof(SimulationCompletedEvent) => MessageSerialization.Serialize(MessageSerialization.Deserialize<SimulationCompletedEvent>(message.PayloadJson)),
            nameof(RiskLimitBreachedEvent) => MessageSerialization.Serialize(MessageSerialization.Deserialize<RiskLimitBreachedEvent>(message.PayloadJson)), // Phase4E additive event
            _ => message.PayloadJson,
        };
    }

    private void LogSafe(string eventName, Exception exception) =>
        _logger.LogWarning("{Event} ExceptionType={ExceptionType}", eventName, exception.GetType().FullName); // no payload/key/secret/message

    private static int ReadInt(IConfiguration configuration, string key, int fallback) => int.TryParse(configuration[key], out var value) ? value : fallback;

    private static string SafeName(string value)
    {
        var trimmed = string.IsNullOrWhiteSpace(value) ? "worker" : value.Trim();
        return trimmed.Length <= 128 ? trimmed : trimmed[..128];
    }
}
