using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using PortfolioRisk.Application.AsyncProcessing;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace PortfolioRisk.Infrastructure.AsyncProcessing;

public sealed class RabbitMqMessageBus : IMessageBus, IMessageConsumer, IAsyncDisposable
{
    public const string MeterName = "PortfolioRisk.Async";
    public const string QueueDepthMetric = "portfolio_risk_rabbitmq_queue_depth";
    public const string RetriesMetric = "portfolio_risk_rabbitmq_retries_total";
    public const string FailuresMetric = "portfolio_risk_rabbitmq_failures_total";
    public const string ProcessingTimeMetric = "portfolio_risk_rabbitmq_processing_time_ms";
    public const string PublishedMetric = "portfolio_risk_outbox_published_total";

    private static readonly Meter Meter = new(MeterName);
    private static readonly Counter<long> Retries = Meter.CreateCounter<long>(RetriesMetric);
    private static readonly Counter<long> Failures = Meter.CreateCounter<long>(FailuresMetric);
    private static readonly Histogram<double> ProcessingTime = Meter.CreateHistogram<double>(ProcessingTimeMetric);
    private static readonly Counter<long> Published = Meter.CreateCounter<long>(PublishedMetric);

    private readonly ILogger<RabbitMqMessageBus> _logger;
    private readonly RetryPolicy _retryPolicy;
    private readonly ConnectionFactory _connectionFactory;
    private readonly SemaphoreSlim _connectLock = new(1, 1);
    private readonly SemaphoreSlim _topologyLock = new(1, 1);
    private readonly ushort _prefetchCount;
    private IConnection? _connection;
    private bool _topologyDeclared;
    private bool _disposed;

    public RabbitMqMessageBus(ILogger<RabbitMqMessageBus> logger, RetryPolicy retryPolicy, IConfiguration configuration)
    {
        _logger = logger;
        _retryPolicy = retryPolicy;
        var uri = FirstConfigured(configuration,
                "RabbitMQ:Uri",
                "RabbitMQ__Uri",
                "RabbitMQ",
                "RabbitMq",
                "RABBITMQ_URI",
                "RABBITMQ_URL")
            ?? "amqp://localhost:5672";
        _connectionFactory = new ConnectionFactory
        {
            Uri = new Uri(uri),
            ClientProvidedName = "portfolio-risk-phase4d",
            AutomaticRecoveryEnabled = true,
            TopologyRecoveryEnabled = true,
        };
        var prefetchValue = configuration["RabbitMQ:PrefetchCount"] ?? configuration["RabbitMQ__PrefetchCount"];
        _prefetchCount = (ushort)Math.Clamp(int.TryParse(prefetchValue, out var prefetch) ? prefetch : 4, 1, 100);
    }

    public async Task PublishAsync(MessageEnvelope message, CancellationToken cancellationToken = default)
    {
        MessageContractValidator.Validate(message);
        var connection = await GetConnectionAsync(cancellationToken);
        await DeclareTopologyAsync(connection, cancellationToken);

        var options = new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true);
        await using var channel = await connection.CreateChannelAsync(options, cancellationToken);
        var body = Encoding.UTF8.GetBytes(MessageSerialization.Serialize(message));
        var properties = new BasicProperties
        {
            Persistent = true,
            ContentType = MessageSerialization.ContentType,
            ContentEncoding = MessageSerialization.ContentEncoding,
            CorrelationId = message.CorrelationId,
            MessageId = message.MessageId.ToString("D"),
            Type = message.MessageType,
            Timestamp = new AmqpTimestamp(message.CreatedAtUtc.ToUnixTimeSeconds()),
            Headers = BuildHeaders(message),
        };

        try
        {
            await channel.BasicPublishAsync(message.Exchange, message.RoutingKey, mandatory: true, properties, body, cancellationToken);
            Published.Add(1, new TagList { { "message_type", message.MessageType } });
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            Failures.Add(1, new TagList { { "operation", "publish" }, { "message_type", message.MessageType } });
            LogSafe("rabbitmq_publish_failed", message.MessageType, exception);
            throw new RetryableMessageException("RabbitMQ publisher confirmation or routing failed.", exception);
        }
    }

    public async Task ConsumeAsync(
        string queueName,
        Func<MessageEnvelope, CancellationToken, Task> handler,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(queueName);
        ArgumentNullException.ThrowIfNull(handler);
        var connection = await GetConnectionAsync(cancellationToken);
        await DeclareTopologyAsync(connection, cancellationToken);
        var consumerChannelOptions = new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true);
        await using var channel = await connection.CreateChannelAsync(consumerChannelOptions, cancellationToken);
        await channel.BasicQosAsync(0, _prefetchCount, global: false, cancellationToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, eventArgs) =>
        {
            var deliveryTag = eventArgs.DeliveryTag;
            var started = Stopwatch.GetTimestamp();
            var messageType = eventArgs.BasicProperties.Type ?? GetHeader(eventArgs.BasicProperties.Headers, "message-type")?.ToString() ?? "unknown";
            try
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return; // leave delivery unacked; broker redelivers after restart/cancel; no poison/DLQ on graceful shutdown
                }

                var envelope = DeserializeAndValidate(eventArgs);
                await handler(envelope, cancellationToken);
                await channel.BasicAckAsync(deliveryTag, multiple: false, CancellationToken.None);
            }
            catch (PoisonMessageException exception)
            {
                Failures.Add(1, new TagList { { "operation", "consume" }, { "reason", "poison" } });
                LogSafe("rabbitmq_poison_message", messageType, exception);
                await SafeNackAsync(channel, deliveryTag, requeue: false); // bound DLX + DLQ; original is not acked
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return; // graceful shutdown: leave unacked for redelivery; no indefinite lock
            }
            catch (Exception exception)
            {
                Failures.Add(1, new TagList { { "operation", "consume" }, { "reason", "retryable" } });
                LogSafe("rabbitmq_consume_failed", messageType, exception);
                await RetryOrDeadLetterAsync(channel, eventArgs, exception, cancellationToken);
            }
            finally
            {
                ProcessingTime.Record(Stopwatch.GetElapsedTime(started).TotalMilliseconds, new TagList { { "message_type", messageType } });
            }
        };

        var consumerTag = await channel.BasicConsumeAsync(queueName, autoAck: false, consumer, cancellationToken);
        try
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // graceful shutdown
        }
        finally
        {
            if (!string.IsNullOrWhiteSpace(consumerTag))
            {
                try { await channel.BasicCancelAsync(consumerTag, noWait: false, CancellationToken.None); } catch { /* shutdown safe */ }
            }
        }
    }

    public async Task<long> GetQueueDepthAsync(string queueName, CancellationToken cancellationToken = default)
    {
        var connection = await GetConnectionAsync(cancellationToken);
        await DeclareTopologyAsync(connection, cancellationToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
        var result = await channel.QueueDeclarePassiveAsync(queueName, cancellationToken);
        return result.MessageCount;
    }

    public async Task<bool> CheckConnectivityAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var connection = await GetConnectionAsync(cancellationToken); if (!connection.IsOpen) return false;
            await DeclareTopologyAsync(connection, cancellationToken);
            await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken); // created + closed safely
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            LogSafe("rabbitmq_health_check_failed", "health", exception); return false; // no raw connection/secret output
        }
    }

    public async Task<long> GetConsumerCountAsync(string queueName, CancellationToken cancellationToken = default)
    {
        var connection = await GetConnectionAsync(cancellationToken); await DeclareTopologyAsync(connection, cancellationToken); await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken); var result = await channel.QueueDeclarePassiveAsync(queueName, cancellationToken); return result.ConsumerCount;
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        if (_connection is not null)
        {
            try { await _connection.CloseAsync(CancellationToken.None); } catch { /* graceful shutdown */ }
            await _connection.DisposeAsync();
            _connection = null;
        }
        _connectLock.Dispose();
        _topologyLock.Dispose();
    }

    private async Task RetryOrDeadLetterAsync(IChannel channel, BasicDeliverEventArgs eventArgs, Exception exception, CancellationToken cancellationToken)
    {
        var messageType = eventArgs.BasicProperties.Type ?? "unknown";
        var retryCount = GetRetryCount(eventArgs.BasicProperties.Headers);
        if (!RetryPolicy.IsRetryable(exception))
        {
            await SafeNackAsync(channel, eventArgs.DeliveryTag, requeue: false); // poison/non-retryable → DLQ
            return;
        }

        var nextRetryCount = retryCount + 1;
        if (!_retryPolicy.ShouldRetry(nextRetryCount, retryable: true))
        {
            await SafeNackAsync(channel, eventArgs.DeliveryTag, requeue: false); // max attempts → DLQ; no silently dropped message
            return;
        }

        try
        {
            var envelope = DeserializeAndValidate(eventArgs);
            var retryMessage = envelope with { RetryCount = nextRetryCount };
            var retryBody = Encoding.UTF8.GetBytes(MessageSerialization.Serialize(retryMessage));
            var headers = BuildHeaders(retryMessage);
            headers["x-original-message-id"] = eventArgs.BasicProperties.MessageId ?? envelope.MessageId.ToString("D");
            var properties = new BasicProperties
            {
                Persistent = true,
                ContentType = MessageSerialization.ContentType,
                ContentEncoding = MessageSerialization.ContentEncoding,
                CorrelationId = retryMessage.CorrelationId,
                MessageId = retryMessage.MessageId.ToString("D"),
                Type = retryMessage.MessageType,
                Timestamp = eventArgs.BasicProperties.Timestamp,
                Headers = headers,
            };

            await Task.Delay(_retryPolicy.GetDelay(nextRetryCount), cancellationToken);
            await PublishRawRetryAsync(channel, retryMessage.Exchange, retryMessage.RoutingKey, properties, retryBody, cancellationToken);
            Retries.Add(1, new TagList { { "message_type", messageType } });
            await SafeAckAsync(channel, eventArgs.DeliveryTag);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return; // leave original unacked; broker can redeliver; no indefinite lock
        }
        catch (PoisonMessageException poison)
        {
            LogSafe("rabbitmq_poison_message", messageType, poison);
            await SafeNackAsync(channel, eventArgs.DeliveryTag, requeue: false);
        }
        catch (Exception retryException)
        {
            Failures.Add(1, new TagList { { "operation", "retry" }, { "reason", retryException.GetType().Name } });
            LogSafe("rabbitmq_retry_failed", messageType, retryException);
            // Bounded consumer retry cannot recover retry-publishing infrastructure; DLQ rather than silently drop. Original retryable failure remains inspectable.
            await SafeNackAsync(channel, eventArgs.DeliveryTag, requeue: false);
        }
    }

    private async Task PublishRawRetryAsync(IChannel channel, string exchange, string routingKey, BasicProperties properties, byte[] body, CancellationToken cancellationToken)
    {
        // Retry publishing uses an already validated envelope, publisher confirms, and no extra wrapper.
        await channel.BasicPublishAsync(exchange, routingKey, mandatory: true, properties, body, cancellationToken);
    }

    private static async Task SafeAckAsync(IChannel channel, ulong deliveryTag)
    {
        try { await channel.BasicAckAsync(deliveryTag, multiple: false, CancellationToken.None); } catch { /* redelivery + idempotency protect */ }
    }

    private static async Task SafeNackAsync(IChannel channel, ulong deliveryTag, bool requeue)
    {
        try { await channel.BasicNackAsync(deliveryTag, multiple: false, requeue, CancellationToken.None); } catch { /* shutdown/redelivery safe */ }
    }

    private static MessageEnvelope DeserializeAndValidate(BasicDeliverEventArgs eventArgs)
    {
        try
        {
            var raw = Encoding.UTF8.GetString(eventArgs.Body.Span);
            var message = MessageSerialization.Deserialize<MessageEnvelope>(raw);
            MessageContractValidator.Validate(message);
            if (GetHeader(eventArgs.BasicProperties.Headers, "schema-version")?.ToString() is { } headerVersion
                && int.TryParse(headerVersion, out var version)
                && version != message.SchemaVersion)
            {
                throw new UnsupportedSchemaVersionException(message.MessageType, version);
            }
            return message;
        }
        catch (PoisonMessageException) { throw; }
        catch (UnsupportedSchemaVersionException) { throw; }
        catch (MessageContractException exception) { throw new PoisonMessageException("Message contract validation failed.", exception); }
        catch (Exception exception) when (exception is NotSupportedException or ArgumentException)
        {
            throw new PoisonMessageException("Message payload cannot be read safely.", exception);
        }
    }

    private static int GetRetryCount(IDictionary<string, object?>? headers)
    {
        if (GetHeader(headers, "x-retry-count") is { } value && int.TryParse(value.ToString(), out var count)) return Math.Max(0, count);
        if (GetHeader(headers, "x-retry-count") is byte[] bytes && int.TryParse(Encoding.UTF8.GetString(bytes), out var byteCount)) return Math.Max(0, byteCount);
        return 0;
    }

    private static object? GetHeader(IDictionary<string, object?>? headers, string name) =>
        headers is not null && headers.TryGetValue(name, out var value) ? value : null;

    private static IDictionary<string, object?> BuildHeaders(MessageEnvelope message) => new Dictionary<string, object?>
    {
        ["correlation-id"] = message.CorrelationId,
        ["trace-id"] = message.TraceId,
        ["traceparent"] = message.TraceParent ?? string.Empty,
        ["tracestate"] = message.TraceState ?? string.Empty,
        ["request-id"] = message.RequestId.ToString("D"),
        ["organization-id"] = message.OrganizationId.ToString("D"),
        ["portfolio-id"] = message.PortfolioId?.ToString("D") ?? string.Empty,
        ["idempotency-key"] = message.IdempotencyKey,
        ["schema-version"] = message.SchemaVersion,
        ["message-type"] = message.MessageType,
        ["x-retry-count"] = message.RetryCount,
        ["x-original-message-id"] = message.MessageId.ToString("D"),
    };

    private static string? FirstConfigured(IConfiguration configuration, params string[] keys)
    {
        foreach (var key in keys)
        {
            var value = configuration[key];
            if (!string.IsNullOrWhiteSpace(value)) return value;
        }
        return null;
    }

    private async Task<IConnection> GetConnectionAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_connection is { IsOpen: true }) return _connection;
        await _connectLock.WaitAsync(cancellationToken);
        try
        {
            if (_connection is { IsOpen: true }) return _connection;
            _connection = await _connectionFactory.CreateConnectionAsync(cancellationToken);
            _topologyDeclared = false;
            return _connection;
        }
        finally { _connectLock.Release(); }
    }

    private async Task DeclareTopologyAsync(IConnection connection, CancellationToken cancellationToken)
    {
        if (_topologyDeclared) return;
        await _topologyLock.WaitAsync(cancellationToken);
        try
        {
            if (_topologyDeclared) return;

            await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
            // Required durable exchanges.
            await channel.ExchangeDeclareAsync(RabbitMqContracts.CommandsExchange, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: cancellationToken);
            await channel.ExchangeDeclareAsync(RabbitMqContracts.EventsExchange, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: cancellationToken);
            await channel.ExchangeDeclareAsync(RabbitMqContracts.CommandsDlqExchange, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: cancellationToken);
            await channel.ExchangeDeclareAsync(RabbitMqContracts.EventsDlqExchange, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: cancellationToken);

            // Required durable dead-letter queues + matching DLX bindings.
            await channel.QueueDeclareAsync(RabbitMqContracts.CommandsDlqQueue, durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);
            await channel.QueueBindAsync(RabbitMqContracts.CommandsDlqQueue, RabbitMqContracts.CommandsDlqExchange, "#", cancellationToken: cancellationToken);
            await channel.QueueDeclareAsync(RabbitMqContracts.EventsDlqQueue, durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);
            await channel.QueueBindAsync(RabbitMqContracts.EventsDlqQueue, RabbitMqContracts.EventsDlqExchange, "#", cancellationToken: cancellationToken);

            // Only consumer in Phase4D; no unused command/event consumers or queues.
            var arguments = new Dictionary<string, object?> { ["x-dead-letter-exchange"] = RabbitMqContracts.CommandsDlqExchange };
            await channel.QueueDeclareAsync(RabbitMqContracts.SimulationQueue, durable: true, exclusive: false, autoDelete: false, arguments: arguments, cancellationToken: cancellationToken);
            await channel.QueueBindAsync(RabbitMqContracts.SimulationQueue, RabbitMqContracts.CommandsExchange, RabbitMqContracts.RoutingSimulationRunMonteCarlo, cancellationToken: cancellationToken);

            // Phase4H `SimulationCompletedEvent`; durable completion queue + minimal idempotent receipt consumer. `simulation.completed` no longer unrouted.
            var completionArguments = new Dictionary<string, object?> { ["x-dead-letter-exchange"] = RabbitMqContracts.EventsDlqExchange };
            await channel.QueueDeclareAsync(RabbitMqContracts.SimulationCompletedQueue, durable: true, exclusive: false, autoDelete: false, arguments: completionArguments, cancellationToken: cancellationToken);
            await channel.QueueBindAsync(RabbitMqContracts.SimulationCompletedQueue, RabbitMqContracts.EventsExchange, RabbitMqContracts.RoutingSimulationCompleted, cancellationToken: cancellationToken);

            // Phase4E `RiskLimitBreachedEvent`; event output + verification consumer, no external notification consumer.
            var eventArguments = new Dictionary<string, object?> { ["x-dead-letter-exchange"] = RabbitMqContracts.EventsDlqExchange };
            await channel.QueueDeclareAsync(RabbitMqContracts.RiskLimitQueue, durable: true, exclusive: false, autoDelete: false, arguments: eventArguments, cancellationToken: cancellationToken);
            await channel.QueueBindAsync(RabbitMqContracts.RiskLimitQueue, RabbitMqContracts.EventsExchange, RabbitMqContracts.RoutingRiskLimitBreached, cancellationToken: cancellationToken);
            _topologyDeclared = true;
        }
        finally { _topologyLock.Release(); }
    }

    private void LogSafe(string eventName, string messageType, Exception exception)
    {
        // No payload, key, JWT, secret, raw exception message, correlation payload, or connection string in logs.
        _logger.LogWarning("{Event} MessageType={MessageType} ExceptionType={ExceptionType}", eventName, messageType, exception.GetType().FullName);
    }
}
