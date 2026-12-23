using Microsoft.Extensions.Options;
using PortfolioRisk.Application.MarketData.Candles;
using PortfolioRisk.Infrastructure.MarketData;
using PortfolioRisk.Infrastructure.MarketData.Candles;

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

        // Historical candle providers (pluggable; no secrets in repo)
        services.AddOptions<HistoryMarketDataOptions>()
            .Bind(configuration.GetSection("Data:History"));
        services.AddOptions<TwelveDataOptions>()
            .Bind(configuration.GetSection("TwelveData"))
            .Bind(configuration.GetSection("Data:TwelveData"))
            .PostConfigure(options =>
            {
                if (string.IsNullOrWhiteSpace(options.ApiKey))
                {
                    var env = Environment.GetEnvironmentVariable("TWELVEDATA_API_KEY")
                              ?? Environment.GetEnvironmentVariable("Data__TwelveData__ApiKey");
                    if (!string.IsNullOrWhiteSpace(env)) options.ApiKey = env.Trim();
                }
            });
        services.AddScoped<ICandleProvider, YfinanceStoredCandleProvider>();
        services.AddScoped<ICandleProvider, FinnhubCandleProvider>();
        services.AddScoped<ICandleProvider, TwelveDataCandleProvider>();
        services.AddScoped<ICandleProviderRouter, CandleProviderRouter>();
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
