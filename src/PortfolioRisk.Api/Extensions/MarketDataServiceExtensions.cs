using Microsoft.Extensions.Options;
using PortfolioRisk.Infrastructure.MarketData;

namespace PortfolioRisk.Api.Extensions;

public static class MarketDataServiceExtensions
{
    public static IServiceCollection AddMarketDataServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<FinnhubMarketDataOptions>()
            .Bind(configuration.GetSection("Finnhub"))
            .PostConfigure(options =>
            {
                // Env-only secret fallback; never commit keys.
                if (string.IsNullOrWhiteSpace(options.ApiKey))
                {
                    var env = Environment.GetEnvironmentVariable("FINNHUB_API_KEY");
                    if (!string.IsNullOrWhiteSpace(env)) options.ApiKey = env.Trim();
                }
            })
            .Validate(options => options.TimeoutSeconds > 0, "Finnhub:TimeoutSeconds must be > 0.")
            .ValidateOnStart();

        services.AddSingleton<FinnhubProvider>();
        services.AddSingleton<PortfolioRisk.Application.MarketData.IMarketDataProvider>(sp => sp.GetRequiredService<FinnhubProvider>());
        services.AddSingleton<PortfolioRisk.Application.MarketData.IHistoricalDataProvider>(sp => sp.GetRequiredService<FinnhubProvider>());
        services.AddSingleton<PortfolioRisk.Application.MarketData.IFundamentalDataProvider>(sp => sp.GetRequiredService<FinnhubProvider>());
        services.AddSingleton<PortfolioRisk.Application.MarketData.INewsDataProvider>(sp => sp.GetRequiredService<FinnhubProvider>());
        services.AddHostedService<FinnhubStartupVerificationService>();
        return services;
    }
}

internal sealed class FinnhubStartupVerificationService(FinnhubProvider provider, ILogger<FinnhubStartupVerificationService> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(10));
            await provider.VerifyQuoteAccessAsync(cts.Token).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // Never block startup.
            logger.LogWarning(ex, "Finnhub startup verification failed; continuing with degraded market data");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
