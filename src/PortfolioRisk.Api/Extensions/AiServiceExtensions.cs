using Microsoft.Extensions.Options;
using PortfolioRisk.Application.Abstractions.AI;
using PortfolioRisk.Infrastructure.AI;

namespace PortfolioRisk.Api.Extensions;

public static class AiServiceExtensions
{
    public static IServiceCollection AddPortfolioRiskAi(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<AiOptions>(configuration.GetSection(AiOptions.SectionName));
        services.AddSingleton(sp => { var o = sp.GetRequiredService<IOptions<AiOptions>>().Value; return o; });

        services.AddHttpClient("ai-gemini", (sp, client) =>
        {
            var o = sp.GetRequiredService<IOptions<AiOptions>>().Value;
            client.BaseAddress = new Uri(o.Gemini.BaseUrl);
            client.Timeout = TimeSpan.FromSeconds(o.Guards.TimeoutSeconds);
        });
        services.AddHttpClient("ai-groq", (sp, client) =>
        {
            var o = sp.GetRequiredService<IOptions<AiOptions>>().Value;
            client.BaseAddress = new Uri(o.Groq.BaseUrl);
            client.Timeout = TimeSpan.FromSeconds(o.Guards.TimeoutSeconds);
        });
        services.AddHttpClient("ai-news", (sp, client) =>
        {
            var o = sp.GetRequiredService<IOptions<AiOptions>>().Value;
            client.BaseAddress = new Uri(string.IsNullOrWhiteSpace(o.News.BaseUrl) ? "https://finnhub.io/api/v1" : o.News.BaseUrl);
            client.Timeout = TimeSpan.FromSeconds(o.Guards.TimeoutSeconds);
        });

        services.AddSingleton<IModelCapabilityRegistry, ConfigModelCapabilityRegistry>();
        services.AddSingleton<IFallbackPolicy, DefaultFallbackPolicy>();
        services.AddSingleton<IAiUsageTracker, InMemoryAiUsageTracker>();

        services.AddSingleton<GeminiProvider>();
        services.AddSingleton<GroqProvider>();
        services.AddSingleton<IAIProvider>(sp => sp.GetRequiredService<GeminiProvider>());
        services.AddSingleton<IAIProvider>(sp => sp.GetRequiredService<GroqProvider>());
        services.AddSingleton<IAIProviderRouter, AiProviderRouter>();

        services.AddScoped<IPortfolioSummaryTool, GetPortfolioSummaryTool>();
        services.AddScoped<GetPortfolioSummaryTool>();
        services.AddScoped<IRiskMetricsTool, GetRiskMetricsTool>();
        services.AddScoped<ICompanyFundamentalsTool, GetCompanyFundamentalsTool>();
        services.AddScoped<IExplainMetricTool, ExplainMetricTool>();
        services.AddScoped<INewsTool, GetRecentNewsTool>();

        services.AddScoped<IAgent, PortfolioIntelligenceAgent>();
        services.AddScoped<IAgent, RiskIntelligenceAgent>();
        services.AddScoped<IAgent, EquityResearchAgent>();
        services.AddScoped<IAgent, MarketAnalystAgent>();
        services.AddScoped<IAgent, ReportGeneratorAgent>();
        services.AddScoped<IAgentRouter, AgentRouter>();
        services.AddScoped<IAiAskService, AiAskService>();
        services.AddScoped<IReportGenerationService, ReportGenerationService>();

        // Startup model verification (best-effort): resolve configured Gemini model.
        services.AddHostedService<AiStartupVerificationService>();
        return services;
    }
}

public sealed class AiStartupVerificationService : IHostedService
{
    private readonly IModelCapabilityRegistry _registry;
    private readonly IOptions<AiOptions> _options;
    private readonly ILogger<AiStartupVerificationService> _logger;
    public AiStartupVerificationService(IModelCapabilityRegistry registry, IOptions<AiOptions> options, ILogger<AiStartupVerificationService> logger)
    { _registry = registry; _options = options; _logger = logger; }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            var resolved = await _registry.ResolveModelAsync("gemini", _options.Value.Gemini.Model, cancellationToken);
            if (!string.Equals(resolved, _options.Value.Gemini.Model, StringComparison.OrdinalIgnoreCase))
                _logger.LogWarning("Gemini model substituted at startup. Configured={Configured} Resolved={Resolved}", _options.Value.Gemini.Model, resolved);
            else
                _logger.LogInformation("AI startup verification complete. GeminiModel={Model} GroqModel={Groq}", resolved, _options.Value.Groq.Model);
        }
        catch (Exception ex)
        {
            // Never block startup; AI must not block portfolio/risk features.
            _logger.LogWarning(ex, "AI startup model verification failed; continuing with configured models.");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
