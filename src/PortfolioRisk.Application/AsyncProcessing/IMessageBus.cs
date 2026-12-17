namespace PortfolioRisk.Application.AsyncProcessing;

public interface IMessageBus
{
    Task PublishAsync(MessageEnvelope message, CancellationToken cancellationToken = default);
}

public interface IMessageConsumer
{
    Task ConsumeAsync(
        string queueName,
        Func<MessageEnvelope, CancellationToken, Task> handler,
        CancellationToken cancellationToken = default);
}
