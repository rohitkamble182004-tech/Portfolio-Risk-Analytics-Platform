using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using PortfolioRisk.Api.Health;
using PortfolioRisk.Application.RiskManagement;
using PortfolioRisk.Infrastructure;
using PortfolioRisk.Infrastructure.AsyncProcessing;

namespace PortfolioRisk.Api.Extensions;


public static class HealthCheckExtensions
{
    public const string Phase4eReadyTag = "phase4e";

    public static IServiceCollection AddPortfolioRiskHealthChecks(this IServiceCollection services, IConfiguration configuration)
    {
        var enableRiskEngineHealth = configuration.GetValue("FEATURE__ENABLE_GRPC_ENGINE_HEALTH", true);
        var builder = services.AddHealthChecks();

        services.AddSingleton<RabbitMqMessageBus>(); // health + async outbox inspection; no JWT/payload output
        services.AddSingleton(RiskMonitoringMetrics.Shared);

        // Phase4E infrastructure checks are exposed on `/health/ready-phase4e` + granular `/health/*`; `/health/ready` remains Python-engine readiness (accepted Phase2 contract).
        builder.AddCheck<PostgreSqlHealthCheck>(PostgreSqlHealthCheck.Name, tags: [Phase4eReadyTag]);
        builder.AddCheck<RedisCacheHealthCheck>(RedisCacheHealthCheck.Name, tags: [Phase4eReadyTag]);
        builder.AddCheck<RabbitMqHealthCheck>(RabbitMqHealthCheck.Name, tags: [Phase4eReadyTag]);
        builder.AddCheck<WorkerHealthCheck>(WorkerHealthCheck.Name, tags: [Phase4eReadyTag]);
        builder.AddCheck<OutboxPublisherHealthCheck>(OutboxPublisherHealthCheck.Name, tags: [Phase4eReadyTag]);

        if (enableRiskEngineHealth)
        {
            builder.AddCheck<RiskEngineHealthCheck>(RiskEngineHealthCheck.Name, tags: [RiskEngineHealthCheck.ReadyTag, Phase4eReadyTag]); // Python `RiskEngineService` + generated gRPC
        }
        return services;
    }

    public static IEndpointRouteBuilder MapPortfolioRiskHealthChecks(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapHealthChecks("/health/live", new HealthCheckOptions
        {
            Predicate = _ => false, // process only; no external dependencies
            ResponseWriter = WriteHealthResponse,
        }).WithTags("ops").WithSummary("Process liveness. Does not call PostgreSQL, Redis, RabbitMQ, or Python.");

        endpoints.MapHealthChecks("/health/ready", new HealthCheckOptions
        {
            Predicate = check => check.Tags.Contains(RiskEngineHealthCheck.ReadyTag),
            ResponseWriter = WriteHealthResponse,
        }).WithTags("ops").WithSummary("Readiness for Phase 2 Python gRPC risk-engine checks only.");

        endpoints.MapHealthChecks("/health/startup", new HealthCheckOptions
        {
            Predicate = check => check.Tags.Contains(RiskEngineHealthCheck.ReadyTag),
            ResponseWriter = WriteHealthResponse,
        }).WithTags("ops").WithSummary("Startup diagnostics; no new bootstrap checks in Phase 2.");

        // Phase4E readiness + granular safe checks. `/health/ready` remains Python-engine readiness; `/health/ready-phase4e` includes infrastructure/worker/outbox.
        endpoints.MapHealthChecks("/health/ready-phase4e", new HealthCheckOptions
        {
            Predicate = check => check.Tags.Contains(Phase4eReadyTag),
            ResponseWriter = WriteHealthResponse,
        }).WithTags("ops").WithSummary("Phase4E readiness: PostgreSQL, Redis, RabbitMQ, Python gRPC, Worker, Outbox; safe output only.");

        endpoints.MapHealthChecks("/health/ready-full", new HealthCheckOptions { Predicate = _ => true, ResponseWriter = WriteHealthResponse }).WithTags("ops"); // `/health/*`
        endpoints.MapHealthChecks("/health/postgresql", new HealthCheckOptions { Predicate = check => check.Name == PostgreSqlHealthCheck.Name, ResponseWriter = WriteHealthResponse }).WithTags("ops");
        endpoints.MapHealthChecks("/health/postgres", new HealthCheckOptions { Predicate = check => check.Name == PostgreSqlHealthCheck.Name, ResponseWriter = WriteHealthResponse }).WithTags("ops");
        endpoints.MapHealthChecks("/health/db", new HealthCheckOptions { Predicate = check => check.Name == PostgreSqlHealthCheck.Name, ResponseWriter = WriteHealthResponse }).WithTags("ops");
        endpoints.MapHealthChecks("/health/redis", new HealthCheckOptions { Predicate = check => check.Name == RedisCacheHealthCheck.Name, ResponseWriter = WriteHealthResponse }).WithTags("ops");
        endpoints.MapHealthChecks("/health/cache", new HealthCheckOptions { Predicate = check => check.Name == RedisCacheHealthCheck.Name, ResponseWriter = WriteHealthResponse }).WithTags("ops");
        endpoints.MapHealthChecks("/health/rabbitmq", new HealthCheckOptions { Predicate = check => check.Name == RabbitMqHealthCheck.Name, ResponseWriter = WriteHealthResponse }).WithTags("ops");
        endpoints.MapHealthChecks("/health/rabbit", new HealthCheckOptions { Predicate = check => check.Name == RabbitMqHealthCheck.Name, ResponseWriter = WriteHealthResponse }).WithTags("ops");
        endpoints.MapHealthChecks("/health/mq", new HealthCheckOptions { Predicate = check => check.Name == RabbitMqHealthCheck.Name, ResponseWriter = WriteHealthResponse }).WithTags("ops");
        endpoints.MapHealthChecks("/health/risk-engine", new HealthCheckOptions { Predicate = check => check.Name == RiskEngineHealthCheck.Name, ResponseWriter = WriteHealthResponse }).WithTags("ops");
        endpoints.MapHealthChecks("/health/python", new HealthCheckOptions { Predicate = check => check.Name == RiskEngineHealthCheck.Name, ResponseWriter = WriteHealthResponse }).WithTags("ops");
        endpoints.MapHealthChecks("/health/python-grpc", new HealthCheckOptions { Predicate = check => check.Name == RiskEngineHealthCheck.Name, ResponseWriter = WriteHealthResponse }).WithTags("ops");
        endpoints.MapHealthChecks("/health/grpc", new HealthCheckOptions { Predicate = check => check.Name == RiskEngineHealthCheck.Name, ResponseWriter = WriteHealthResponse }).WithTags("ops");
        endpoints.MapHealthChecks("/health/worker", new HealthCheckOptions { Predicate = check => check.Name == WorkerHealthCheck.Name, ResponseWriter = WriteHealthResponse }).WithTags("ops");
        endpoints.MapHealthChecks("/health/outbox", new HealthCheckOptions { Predicate = check => check.Name == OutboxPublisherHealthCheck.Name, ResponseWriter = WriteHealthResponse }).WithTags("ops");

        return endpoints;
    }

    private static async Task WriteHealthResponse(HttpContext context, HealthReport report)
    {
        var response = context.Response;
        response.ContentType = "application/json; charset=utf-8";
        var payload = new
        {
            status = report.Status.ToString(),
            totalDurationMs = report.TotalDuration.TotalMilliseconds,
            checks = report.Entries.Select(entry => new
            {
                name = entry.Key,
                status = entry.Value.Status.ToString(),
                description = entry.Value.Description,
                durationMs = entry.Value.Duration.TotalMilliseconds,
                data = entry.Value.Data.Where(kvp => kvp.Value is string or bool or int or long or double).ToDictionary(kvp => kvp.Key, kvp => kvp.Value),
                // exception details intentionally omitted
            }),
        };
        await response.WriteAsync(JsonSerializer.Serialize(payload, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
    }
}

