using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using PortfolioRisk.Application.RiskManagement;
using PortfolioRisk.Infrastructure.Caching;

namespace PortfolioRisk.Api.Extensions;

public static class OpenTelemetryExtensions
{
    public const string SourceName = "PortfolioRisk.Api";
    public const string MeterName = "PortfolioRisk.Api";

    public static IServiceCollection AddPortfolioRiskOpenTelemetry(this IServiceCollection services, IConfiguration configuration)
    {
        var serviceName = configuration["OpenTelemetry:ServiceName"] ?? SourceName;
        var endpoint = configuration["OpenTelemetry:Endpoint"];

        var otel = services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(serviceName))
            .WithTracing(tracing =>
            {
                tracing
                    .AddSource(SourceName)
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation();
                if (!string.IsNullOrWhiteSpace(endpoint))
                {
                    tracing.AddOtlpExporter(exporter => exporter.Endpoint = new Uri(endpoint));
                }
            })
            .WithMetrics(metrics =>
            {
                metrics
                    .AddMeter(MeterName)
                    .AddMeter(RedisCacheService.MeterName) // Phase4C cache observability; no key/tenant/payload tags.
                    .AddMeter(RiskMonitoringMetrics.MeterName) // Phase4E risk/limit/worker observability; safe tags only
                    .AddMeter(PortfolioRisk.Infrastructure.AsyncProcessing.RabbitMqMessageBus.MeterName)
                    .AddRuntimeInstrumentation()
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation();
                if (!string.IsNullOrWhiteSpace(endpoint))
                {
                    metrics.AddOtlpExporter(exporter => exporter.Endpoint = new Uri(endpoint));
                }
            })
            .WithLogging(logging =>
            {
                if (!string.IsNullOrWhiteSpace(endpoint))
                {
                    logging.AddOtlpExporter(exporter => exporter.Endpoint = new Uri(endpoint));
                }
            });

        services.Configure<OpenTelemetryLoggerOptions>(options =>
        {
            options.IncludeScopes = true;
            options.IncludeFormattedMessage = true;
        });

        _ = otel;
        return services;
    }
}
