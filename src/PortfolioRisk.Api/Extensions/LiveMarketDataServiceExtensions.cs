using Microsoft.Extensions.Options;
using PortfolioRisk.Api.Clients;
using PortfolioRisk.Api.Hubs;

namespace PortfolioRisk.Api.Extensions;

public static class LiveMarketDataServiceExtensions
{
    public static IServiceCollection AddLiveMarketDataProxy(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<MarketDataServiceOptions>()
            .Bind(configuration.GetSection("MarketDataService"))
            .PostConfigure(options =>
            {
                if (string.IsNullOrWhiteSpace(options.BaseUrl))
                {
                    var env = Environment.GetEnvironmentVariable("MARKET_DATA_SERVICE_URL");
                    if (!string.IsNullOrWhiteSpace(env)) options.BaseUrl = env.Trim();
                }
            })
            .Validate(options => Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out _), "MarketDataService:BaseUrl must be an absolute URL.")
            .ValidateOnStart();

        services.AddHttpClient<ILiveMarketDataProxy, LiveMarketDataProxy>((sp, client) =>
        {
            var baseUrl = sp.GetRequiredService<IOptions<MarketDataServiceOptions>>().Value.BaseUrl.TrimEnd('/') + "/";
            client.BaseAddress = new Uri(baseUrl, UriKind.Absolute);
        });

        // Phase 4: SignalR hub + Redis relay.
        services.Configure<MarketHubOptions>(configuration.GetSection(MarketHubOptions.SectionName));
        services.AddSignalR();
        services.AddSingleton(sp =>
            new MarketHubConnectionLimiter(sp.GetRequiredService<IOptions<MarketHubOptions>>().Value.MaxConnectionsPerUser));
        services.AddSingleton<IMarketEventSink, MarketHubEventSink>();
        services.AddHttpClient<ILiveMarketSubscriptionClient, LiveMarketSubscriptionClient>((sp, client) =>
        {
            var baseUrl = sp.GetRequiredService<IOptions<MarketDataServiceOptions>>().Value.BaseUrl.TrimEnd('/') + "/";
            client.BaseAddress = new Uri(baseUrl, UriKind.Absolute);
        });
        services.AddHostedService<MarketRedisRelay>();
        return services;
    }
}
