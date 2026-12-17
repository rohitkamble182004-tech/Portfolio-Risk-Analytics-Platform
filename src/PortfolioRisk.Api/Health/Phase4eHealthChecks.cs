using Microsoft.Extensions.Diagnostics.HealthChecks;
using PortfolioRisk.Infrastructure.AsyncProcessing;
using PortfolioRisk.Infrastructure.Caching;

namespace PortfolioRisk.Api.Health;

public sealed class RedisCacheHealthCheck(RedisCacheService redisCacheService) : IHealthCheck
{
    public const string Name = "redis";

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try { return await redisCacheService.CheckHealthAsync(cancellationToken) ? HealthCheckResult.Healthy("Redis is reachable.") : HealthCheckResult.Unhealthy("Redis is unavailable."); }
        catch { return HealthCheckResult.Unhealthy("Redis health check failed."); } // no raw error / key output
    }
}

public sealed class RabbitMqHealthCheck(RabbitMqMessageBus messageBus) : IHealthCheck
{
    public const string Name = "rabbitmq";

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var connected = await messageBus.CheckConnectivityAsync(cancellationToken); // safe `CheckConnectivityAsync`; no raw provider error
        if (!connected) return HealthCheckResult.Unhealthy("RabbitMQ is unavailable.");
        return HealthCheckResult.Healthy("RabbitMQ and durable topology are reachable.", new Dictionary<string, object>
        {
            ["simulationConsumers"] = await SafeConsumerCountAsync(messageBus, PortfolioRisk.Application.AsyncProcessing.RabbitMqContracts.SimulationQueue, cancellationToken),
            ["riskLimitConsumers"] = await SafeConsumerCountAsync(messageBus, PortfolioRisk.Application.AsyncProcessing.RabbitMqContracts.RiskLimitQueue, cancellationToken),
            ["simulationQueueDepth"] = await SafeQueueDepthAsync(messageBus, PortfolioRisk.Application.AsyncProcessing.RabbitMqContracts.SimulationQueue, cancellationToken),
            ["riskLimitQueueDepth"] = await SafeQueueDepthAsync(messageBus, PortfolioRisk.Application.AsyncProcessing.RabbitMqContracts.RiskLimitQueue, cancellationToken),
            ["commandsDlqDepth"] = await SafeQueueDepthAsync(messageBus, PortfolioRisk.Application.AsyncProcessing.RabbitMqContracts.CommandsDlqQueue, cancellationToken),
            ["eventsDlqDepth"] = await SafeQueueDepthAsync(messageBus, PortfolioRisk.Application.AsyncProcessing.RabbitMqContracts.EventsDlqQueue, cancellationToken),
        });
    }

    private static async Task<long> SafeConsumerCountAsync(RabbitMqMessageBus messageBus, string queue, CancellationToken cancellationToken)
    { try { return await messageBus.GetConsumerCountAsync(queue, cancellationToken); } catch { return -1; } }

    private static async Task<long> SafeQueueDepthAsync(RabbitMqMessageBus messageBus, string queue, CancellationToken cancellationToken)
    { try { return await messageBus.GetQueueDepthAsync(queue, cancellationToken); } catch { return -1; } }
}
