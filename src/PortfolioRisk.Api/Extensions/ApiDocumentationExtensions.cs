using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace PortfolioRisk.Api.Extensions;

public static class ApiDocumentationExtensions
{
    public static IServiceCollection AddPortfolioRiskApiDocumentation(this IServiceCollection services)
    {
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(ConfigureSwagger);
        return services;
    }

    private static void ConfigureSwagger(SwaggerGenOptions options)
    {
        options.SwaggerDoc("v1", new OpenApiInfo
        {
            Title = "Portfolio Risk API",
            Version = "v1",
            Description = "Phase 2 minimal ASP.NET Core shell. No portfolio, holdings, risk, simulation, or authentication endpoints are exposed. Python gRPC service is internal only.",
        });

        options.DocumentFilter<HealthCheckOpenApiDocumentFilter>();

        // No security scheme in Phase 2; do not imply JWT authentication is implemented.
    }

    private sealed class HealthCheckOpenApiDocumentFilter : IDocumentFilter
    {
        public void Apply(OpenApiDocument swaggerDoc, DocumentFilterContext context)
        {
            AddHealthPath(swaggerDoc, "/health/live", "Process liveness. Does not call PostgreSQL, Redis, RabbitMQ, or Python.");
            AddHealthPath(swaggerDoc, "/health/ready", "Readiness for Phase 2 Python gRPC risk-engine checks only.");
            AddHealthPath(swaggerDoc, "/health/startup", "Startup diagnostics; no new bootstrap checks in Phase 2.");
        }

        private static void AddHealthPath(OpenApiDocument document, string path, string summary)
        {
            if (document.Paths.ContainsKey(path)) return;
            var operation = new OpenApiOperation
            {
                Summary = summary,
                Responses = new OpenApiResponses { ["200"] = new OpenApiResponse { Description = "Health report." } },
            };
            var pathItem = new OpenApiPathItem();
            pathItem.Operations ??= new Dictionary<HttpMethod, OpenApiOperation>();
            pathItem.Operations[HttpMethod.Get] = operation;
            document.Paths.Add(path, pathItem);
        }
    }

    public static WebApplication UsePortfolioRiskApiDocumentation(this WebApplication app)
    {
        if (app.Environment.IsDevelopment() || app.Configuration.GetValue("OpenApi:EnabledInProduction", false))
        {
            app.UseSwagger();
            app.UseSwaggerUI(swagger =>
            {
                swagger.SwaggerEndpoint("/swagger/v1/swagger.json", "Portfolio Risk API v1");
                swagger.RoutePrefix = "swagger";
            });
        }
        return app;
    }
}
