using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using PortfolioRisk.Application.AsyncProcessing;
using PortfolioRisk.Domain.AsyncProcessing;
using PortfolioRisk.Infrastructure.AsyncProcessing;
using PortfolioRisk.Infrastructure.Persistence;

namespace PortfolioRisk.Infrastructure;

public sealed class PostgreSqlHealthCheck(PortfolioRiskDbContext dbContext) : IHealthCheck
{
    public const string Name = "postgresql";

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try { return await dbContext.Database.CanConnectAsync(cancellationToken) ? HealthCheckResult.Healthy("PostgreSQL is reachable.") : HealthCheckResult.Unhealthy("PostgreSQL is unavailable."); }
        catch { return HealthCheckResult.Unhealthy("PostgreSQL health check failed."); } // no connection string or raw provider error
    }
}

public sealed class WorkerHealthCheck(RabbitMqMessageBus messageBus, PortfolioRiskDbContext dbContext) : IHealthCheck
{
    public const string Name = "worker";

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            var simulationConsumer = await messageBus.GetConsumerCountAsync(RabbitMqContracts.SimulationQueue, cancellationToken);
            var riskLimitConsumer = await messageBus.GetConsumerCountAsync(RabbitMqContracts.RiskLimitQueue, cancellationToken);
            var databaseReady = await dbContext.Database.CanConnectAsync(cancellationToken);
            return simulationConsumer > 0 && riskLimitConsumer > 0 && databaseReady ? HealthCheckResult.Healthy("Required worker consumers are registered and PostgreSQL is reachable.") : HealthCheckResult.Unhealthy("Required worker consumers or PostgreSQL are unavailable.");
        }
        catch { return HealthCheckResult.Unhealthy("Worker health check failed."); }
    }
}

public sealed class OutboxPublisherHealthCheck(PortfolioRiskDbContext dbContext, RabbitMqMessageBus messageBus) : IHealthCheck
{
    public const string Name = "outbox_publisher";

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            var canConnect = await dbContext.Database.CanConnectAsync(cancellationToken); var rabbit = await messageBus.CheckConnectivityAsync(cancellationToken); if (!canConnect || !rabbit) return HealthCheckResult.Unhealthy("Outbox dependencies are unavailable.");
            var pending = await dbContext.OutboxMessages.IgnoreQueryFilters().CountAsync(o => o.PublishedAtUtc == null && o.Status != OutboxMessageStatuses.DeadLettered && o.Status != OutboxMessageStatuses.Published, cancellationToken);
            var retry = await dbContext.OutboxMessages.IgnoreQueryFilters().CountAsync(o => o.Status == OutboxMessageStatuses.Retry, cancellationToken); var dead = await dbContext.OutboxMessages.IgnoreQueryFilters().CountAsync(o => o.Status == OutboxMessageStatuses.DeadLettered, cancellationToken); var expiredClaims = await dbContext.OutboxMessages.IgnoreQueryFilters().CountAsync(o => o.Status == OutboxMessageStatuses.Publishing && o.LockedUntilUtc != null && o.LockedUntilUtc < DateTimeOffset.UtcNow, cancellationToken);
            return HealthCheckResult.Healthy("Outbox persistence + RabbitMQ are reachable.", new Dictionary<string, object> { ["pending"] = pending, ["retry"] = retry, ["deadLettered"] = dead, ["expiredClaims"] = expiredClaims }); // no payload, key, tenant, secret output
        }
        catch { return HealthCheckResult.Unhealthy("Outbox health check failed."); }
    }
}
