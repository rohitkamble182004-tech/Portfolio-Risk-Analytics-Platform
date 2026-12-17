using System.Diagnostics;
using Grpc.Core;
using Microsoft.Extensions.Options;
using PortfolioRisk.Api.Middleware;
using PortfolioRisk.Application.Abstractions.Risk;
using PortfolioRisk.RiskGrpc.V1;

namespace PortfolioRisk.Api.Extensions;

public static class GrpcClientExtensions
{
    public static IServiceCollection AddRiskEngineGrpcClient(this IServiceCollection services, IConfiguration configuration)
    {
        var riskEngineSection = configuration.GetSection(RiskEngineOptions.SectionName);
        services.Configure<RiskEngineOptions>(riskEngineSection);
        services.AddSingleton(sp =>
        {
            var options = sp.GetRequiredService<IOptions<RiskEngineOptions>>().Value;
            options.Validate();
            return options;
        });
        services.AddHttpContextAccessor();

        services.AddGrpcClient<RiskEngineService.RiskEngineServiceClient>(clientOptions =>
            {
                var address = configuration[$"{RiskEngineOptions.SectionName}:GrpcAddress"] ?? "http://127.0.0.1:50051";
                clientOptions.Address = new Uri(address);
            });

        services.AddSingleton<PortfolioRisk.RiskGrpc.RiskEngineGrpcClient>();
        services.AddSingleton<IRiskEngineClient>(serviceProvider => serviceProvider.GetRequiredService<PortfolioRisk.RiskGrpc.RiskEngineGrpcClient>());

        return services;
    }

    public static Metadata CreateGrpcMetadata(string? correlationId = null, string? requestId = null)
    {
        correlationId ??= Guid.NewGuid().ToString("N");
        requestId ??= Guid.NewGuid().ToString("N");

        var metadata = new Metadata
        {
            { "x-correlation-id", correlationId },
            { "x-request-id", requestId },
        };

        var activity = Activity.Current;
        if (activity is not null)
        {
            if (!string.IsNullOrWhiteSpace(activity.Id))
            {
                // W3C `traceparent`, normally emitted by OpenTelemetry; preserve explicitly if present.
                metadata.Add("traceparent", activity.Id);
            }
            if (!string.IsNullOrWhiteSpace(activity.TraceStateString))
            {
                metadata.Add("tracestate", activity.TraceStateString);
            }
        }

        var baggage = activity?.Baggage.Select(kvp => $"{Uri.EscapeDataString(kvp.Key)}={Uri.EscapeDataString(kvp.Value ?? string.Empty)}").ToArray();
        if (baggage is { Length: > 0 })
        {
            metadata.Add("baggage", string.Join(",", baggage));
        }

        return metadata;
    }

    public static Metadata CreateGrpcMetadataFromHttpContext(HttpContext? httpContext, string? requestId = null)
    {
        var correlationId = CorrelationIdMiddleware.GetCorrelationId(httpContext);
        return CreateGrpcMetadata(correlationId, requestId ?? httpContext?.TraceIdentifier);
    }
}
