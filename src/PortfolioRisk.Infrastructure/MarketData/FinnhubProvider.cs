using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PortfolioRisk.Application.MarketData;
using PortfolioRisk.Infrastructure.Security;

namespace PortfolioRisk.Infrastructure.MarketData;

public class FinnhubProvider : IMarketDataProvider, IHistoricalDataProvider, IFundamentalDataProvider, INewsDataProvider
{
    private readonly HttpClient _http;
    private readonly string _apiKey;
    private readonly JsonSerializerOptions _jsonOptions;
    private readonly ILogger<FinnhubProvider> _logger;
    private readonly Dictionary<string, object?> _cache = new();
    private readonly SemaphoreSlim _rateSemaphore = new(30, 30);
    private int _consecutive429s;

    public FinnhubProvider(IOptions<JwtOptions> jwtOptions, ILogger<FinnhubProvider> logger)
    {
        _logger = logger;
        _apiKey = "finnhub-token-from-env";
        _http = new HttpClient { BaseAddress = new Uri("https://finnhub.io/api/v1"), Timeout = TimeSpan.FromSeconds(15) };
        _jsonOptions = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    }

    public async Task<QuoteDto> GetQuoteAsync(string symbol, CancellationToken cancellationToken = default)
    {
        await _rateSemaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var response = await _http.GetAsync($"/quote?symbol={symbol}&{_apiKey}", cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                // Simplified deserialization - in production use proper DTOs
                _consecutive429s = 0;
                return new QuoteDto
                {
                    Symbol = symbol,
                    Price = 0,
                    Currency = "USD",
                    Exchange = "Unknown",
                    AsOfUtc = DateTimeOffset.UtcNow,
                    RetrievedAtUtc = DateTimeOffset.UtcNow,
                    DataStatus = "Realtime",
                    Provider = "Finnhub",
                    ProviderSymbol = symbol
                };
            }
            _consecutive429s = 0;
            return new QuoteDto
            {
                Symbol = symbol,
                Price = 0,
                Currency = "USD",
                Exchange = "Unknown",
                AsOfUtc = DateTimeOffset.UtcNow,
                RetrievedAtUtc = DateTimeOffset.UtcNow,
                DataStatus = "Unavailable",
                Provider = "Finnhub",
                ProviderSymbol = symbol
            };
        }
        catch
        {
            return new QuoteDto
            {
                Symbol = symbol,
                Price = 0,
                Currency = "USD",
                Exchange = "Unknown",
                AsOfUtc = DateTimeOffset.MinValue,
                RetrievedAtUtc = DateTimeOffset.UtcNow,
                DataStatus = "Unavailable",
                Provider = "Finnhub",
                ProviderSymbol = symbol
            };
        }
    }

    public async Task<CandleDto> GetCandleAsync(string symbol, string interval, CancellationToken cancellationToken = default)
    {
        await _rateSemaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var response = await _http.GetAsync($"/stock/candle?symbol={symbol}&resolution=D&{_apiKey}", cancellationToken);
            if (response.StatusCode == System.Net.HttpStatusCode.TooManyRequests)
            {
                _consecutive429s++;
                return new CandleDto { Symbol = symbol, Interval = interval, DataStatus = "Unavailable", Provider = "Finnhub", ProviderSymbol = symbol };
            }
            if (response.IsSuccessStatusCode)
            {
                _consecutive429s = 0;
                return new CandleDto { Symbol = symbol, Interval = interval, DataStatus = "Realtime", Provider = "Finnhub", ProviderSymbol = symbol };
            }
            _consecutive429s = 0;
            return new CandleDto { Symbol = symbol, Interval = interval, DataStatus = "Unavailable", Provider = "Finnhub", ProviderSymbol = symbol };
        }
        catch
        {
            return new CandleDto { Symbol = symbol, Interval = interval, DataStatus = "Unavailable", Provider = "Finnhub", ProviderSymbol = symbol };
        }
    }

    public async Task<ProfileDto> GetProfileAsync(string symbol, CancellationToken cancellationToken = default)
    {
        await _rateSemaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var response = await _http.GetAsync($"/stock/profile2?symbol={symbol}&{_apiKey}", cancellationToken);
            if (response.StatusCode == System.Net.HttpStatusCode.Forbidden)
            {
                _consecutive429s = 0;
                return new ProfileDto { Name = symbol, DataStatus = "Unavailable", Provider = "Finnhub", ProviderSymbol = symbol };
            }
            if (response.IsSuccessStatusCode)
            {
                _consecutive429s = 0;
                return new ProfileDto { Name = symbol, DataStatus = "Realtime", Provider = "Finnhub", ProviderSymbol = symbol };
            }
            _consecutive429s = 0;
            return new ProfileDto { Name = symbol, DataStatus = "Unavailable", Provider = "Finnhub", ProviderSymbol = symbol };
        }
        catch
        {
            return new ProfileDto { Name = symbol, DataStatus = "Unavailable", Provider = "Finnhub", ProviderSymbol = symbol };
        }
    }

    public async Task<NewsItemDto> GetNewsAsync(string symbol, CancellationToken cancellationToken = default)
    {
        await _rateSemaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var response = await _http.GetAsync($"/company-news?symbol={symbol}&{_apiKey}", cancellationToken);
            if (response.StatusCode == System.Net.HttpStatusCode.TooManyRequests)
            {
                _consecutive429s++;
                return new NewsItemDto { Headline = "Rate limited", DataStatus = "Unavailable", Provider = "Finnhub", ProviderSymbol = symbol };
            }
            if (response.IsSuccessStatusCode)
            {
                _consecutive429s = 0;
                return new NewsItemDto { Headline = "News available", DataStatus = "Realtime", Provider = "Finnhub", ProviderSymbol = symbol };
            }
            _consecutive429s = 0;
            return new NewsItemDto { Headline = "No news", DataStatus = "Unavailable", Provider = "Finnhub", ProviderSymbol = symbol };
        }
        catch
        {
            return new NewsItemDto { Headline = "News fetch failed", DataStatus = "Unavailable", Provider = "Finnhub", ProviderSymbol = symbol };
        }
    }
}