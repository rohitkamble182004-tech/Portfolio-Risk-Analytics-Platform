using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PortfolioRisk.Application.AsyncProcessing;
using PortfolioRisk.Application.Caching;
using PortfolioRisk.Application.PortfolioManagement;
using PortfolioRisk.Application.RiskManagement;
using PortfolioRisk.Application.RiskOrchestration;
using PortfolioRisk.Infrastructure.AsyncProcessing;
using PortfolioRisk.Infrastructure.Caching;
using PortfolioRisk.Infrastructure.PortfolioManagement;
using PortfolioRisk.Infrastructure.RiskManagement;
using PortfolioRisk.Infrastructure.RiskOrchestration;

namespace PortfolioRisk.Infrastructure.Persistence;

public static class PortfolioRiskPersistenceServiceCollectionExtensions
{
    public static IServiceCollection AddPortfolioRiskPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = ResolveConnectionString(configuration);
        var cachePolicy = new CachePolicy();
        configuration.GetSection(CachePolicy.SectionName).Bind(cachePolicy);
        services.AddSingleton(cachePolicy);
        services.AddSingleton<ICacheService, RedisCacheService>(); services.AddSingleton(sp => (RedisCacheService)sp.GetRequiredService<ICacheService>());
        services.AddDbContext<PortfolioRiskDbContext>((_, options) =>
        {
            if (string.IsNullOrWhiteSpace(connectionString)) options.UseNpgsql(); // registration succeeds; connections require configured verified secrets
            else options.UseNpgsql(connectionString);
        });
        services.AddScoped<IPortfolioRepository, EfCorePortfolioRepository>();
        services.AddScoped<DailyPricePortfolioPriceProvider>();
        services.AddScoped<IPortfolioPriceProvider>(sp => new PortfolioRisk.Infrastructure.PortfolioManagement.LiveOverlayPortfolioPriceProvider(
            sp.GetRequiredService<DailyPricePortfolioPriceProvider>(),
            sp.GetService<PortfolioRisk.Application.PortfolioValuation.IPortfolioLivePriceStore>()));
        services.AddScoped<PortfolioApplicationService>();
        services.AddScoped<PortfolioRisk.Application.PortfolioValuation.IPortfolioRiskRecalculator, PortfolioRiskRecalculator>();
        services.AddScoped<ISimulationJobRepository, EfCoreSimulationJobRepository>();
        services.AddScoped<IOutboxStore, EfCoreOutboxStore>();
        services.AddSingleton<RetryPolicy>(_ =>
        {
            var retryPolicy = new RetryPolicy();
            configuration.GetSection(RetryPolicy.SectionName).Bind(retryPolicy);
            return retryPolicy;
        });
        services.AddScoped<SimulationJobService>();
        services.AddScoped<IRiskCalculationRepository, EfCoreRiskCalculationRepository>();
        services.AddScoped<IRiskHistoryRepository, EfCoreRiskHistoryRepository>();
        services.AddScoped<IRiskLimitRepository, EfCoreRiskLimitRepository>();
        services.AddScoped<IRiskMarketDataProvider, DailyPriceRiskMarketDataProvider>();
        services.AddScoped<IRiskCalculationEngine, RiskEngineGrpcCalculationClient>();
        services.AddSingleton(_ =>
        {
            var riskOptions = new RiskOrchestrationOptions();
            configuration.GetSection(RiskOrchestrationOptions.SectionName).Bind(riskOptions);
            return riskOptions;
        });
        services.AddScoped<RiskApplicationService>();
        services.AddScoped<RiskHistoryService>();
        services.AddScoped<RiskLimitService>();
        services.AddScoped<RiskLimitEvaluationService>();
        return services;
    }

    public static string? ResolveConnectionString(IConfiguration configuration)
    {
        var configured = configuration.GetConnectionString("PortfolioRisk") ?? configuration.GetConnectionString("DefaultConnection");
        if (!string.IsNullOrWhiteSpace(configured)) return configured;

        var pythonStyleDatabaseUrl = configuration["DATABASE_URL"];
        if (string.IsNullOrWhiteSpace(pythonStyleDatabaseUrl)) return null;
        return ConvertPythonPostgresUrl(pythonStyleDatabaseUrl);
    }

    public static string ConvertPythonPostgresUrl(string value)
    {
        if (value.StartsWith("postgresql+asyncpg://", StringComparison.OrdinalIgnoreCase)) value = "postgresql://" + value["postgresql+asyncpg://".Length..];
        if (value.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase)) value = "postgresql://" + value["postgres://".Length..];
        if (!value.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase)) return value; // already Npgsql key-value or other Npgsql-compatible string

        var uri = new Uri(value);
        var userInfo = uri.UserInfo.Split(':', 2);
        var username = Uri.UnescapeDataString(userInfo[0]);
        var password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : string.Empty;
        var database = uri.AbsolutePath.TrimStart('/');
        var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
        var sslMode = query["sslmode"];

        var builder = new Npgsql.NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : 5432,
            Database = database,
            Username = username,
            Password = password,
        };
        if (!string.IsNullOrWhiteSpace(sslMode) && Enum.TryParse<Npgsql.SslMode>(sslMode, ignoreCase: true, out var parsed)) builder.SslMode = parsed;
        return builder.ConnectionString;
    }
}
