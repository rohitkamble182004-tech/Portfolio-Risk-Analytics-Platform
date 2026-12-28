using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PortfolioRisk.Application.MarketData;

namespace PortfolioRisk.Infrastructure.MarketData;

public sealed class FinnhubMarketDataOptions
{
    public string ApiKey { get; set; } = string.Empty;
    public string BaseUrl { get; set; } = "https://finnhub.io/api/v1";
    public bool CandlesEnabled { get; set; } = false; // premium on Finnhub free plan
    public int TimeoutSeconds { get; set; } = 15;
}

public class FinnhubProvider : IMarketDataProvider, IHistoricalDataProvider, IFundamentalDataProvider, INewsDataProvider
{
    private readonly HttpClient _http;
    private readonly FinnhubMarketDataOptions _options;
    private readonly ILogger<FinnhubProvider> _logger;
    private int _invalidKeyLogged; // log once, then degrade without retry loops

    public FinnhubProvider(IOptions<FinnhubMarketDataOptions> options, ILogger<FinnhubProvider> logger, HttpClient? httpClient = null)
    {
        _options = options.Value;
        _logger = logger;
        _http = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(Math.Max(1, _options.TimeoutSeconds)) };
        if (_http.BaseAddress is null)
            _http.BaseAddress = new Uri(_options.BaseUrl.TrimEnd('/') + "/", UriKind.Absolute);
    }

    public Task<QuoteDto> GetQuoteAsync(string symbol, CancellationToken cancellationToken = default)
        => GetQuoteInternalAsync(symbol, cancellationToken);

    internal async Task<QuoteDto> GetQuoteInternalAsync(string symbol, CancellationToken cancellationToken = default)
    {
        if (!HasKey())
        {
            LogInvalidKeyOnce();
            return UnavailableQuote(symbol, "InvalidApiKey", "Finnhub (invalid key; quote fallback: yfinance beta)");
        }
        try
        {
            using var response = await _http.GetAsync(BuildUrl("/quote", ("symbol", symbol)), cancellationToken).ConfigureAwait(false);
            var body = await SafeReadBodyAsync(response, cancellationToken).ConfigureAwait(false);
            var status = ClassifyFromBody(response.StatusCode, body);
            if (status == FinnhubCallStatus.InvalidKey) LogInvalidKeyOnce();

            if (status == FinnhubCallStatus.Ok)
            {
                var price = TryReadQuotePriceFromBody(body);
                if (price is > 0)
                {
                    return new QuoteDto
                    {
                        Symbol = symbol,
                        Price = price.Value,
                        Currency = "USD",
                        Exchange = "Unknown",
                        AsOfUtc = DateTimeOffset.UtcNow,
                        RetrievedAtUtc = DateTimeOffset.UtcNow,
                        DataStatus = "Realtime",
                        Provider = "Finnhub",
                        ProviderSymbol = symbol
                    };
                }
                return UnavailableQuote(symbol, "Unavailable", "Finnhub (no quote price; fallback: yfinance beta)");
            }
            return status switch
            {
                FinnhubCallStatus.InvalidKey => UnavailableQuote(symbol, "InvalidApiKey", "Finnhub (invalid key; quote fallback: yfinance beta)"),
                FinnhubCallStatus.PremiumRequired => UnavailableQuote(symbol, "PremiumRequired", "Finnhub (premium required)"),
                FinnhubCallStatus.RateLimited => UnavailableQuote(symbol, "RateLimited", "Finnhub (rate limited)"),
                _ => UnavailableQuote(symbol, "Unavailable", "Finnhub (unavailable; quote fallback: yfinance beta)")
            };
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            _logger.LogWarning(ex, "Finnhub quote failed for {Symbol}; degrading gracefully", symbol);
            return UnavailableQuote(symbol, "Unavailable", "Finnhub (error; quote fallback: yfinance beta)");
        }
    }

    public Task<CandleDto> GetCandleAsync(string symbol, string interval, CancellationToken cancellationToken = default)
        => GetCandleInternalAsync(symbol, interval, cancellationToken);

    internal async Task<CandleDto> GetCandleInternalAsync(string symbol, string interval, CancellationToken cancellationToken = default)
    {
        if (!HasKey())
        {
            LogInvalidKeyOnce();
            return UnavailableCandle(symbol, interval, "InvalidApiKey", "Finnhub (invalid key; history fallback: yfinance beta)");
        }
        if (!_options.CandlesEnabled)
        {
            // Finnhub FREE plan: /stock/candle is premium (403). Do not call by default.
            _logger.LogInformation("Finnhub candles disabled (free-plan premium endpoint); use yfinance history. Symbol={Symbol}", symbol);
            return UnavailableCandle(symbol, interval, "PremiumRequired", "Finnhub (candles premium/disabled; history fallback: yfinance beta)");
        }

        try
        {
            using var response = await _http.GetAsync(BuildUrl("/stock/candle", ("symbol", symbol), ("resolution", "D"), ("from", "0"), ("to", "0")), cancellationToken).ConfigureAwait(false);
            var status = await ClassifyAsync(response, cancellationToken).ConfigureAwait(false);
            if (status == FinnhubCallStatus.Ok)
            {
                return new CandleDto { Symbol = symbol, Interval = interval, DataStatus = "Historical", Provider = "Finnhub", ProviderSymbol = symbol, AsOfUtc = DateTimeOffset.UtcNow };
            }
            return status switch
            {
                FinnhubCallStatus.InvalidKey => UnavailableCandle(symbol, interval, "InvalidApiKey", "Finnhub (invalid key; history fallback: yfinance beta)"),
                FinnhubCallStatus.PremiumRequired => UnavailableCandle(symbol, interval, "PremiumRequired", "Finnhub (candles premium; history fallback: yfinance beta)"),
                FinnhubCallStatus.RateLimited => UnavailableCandle(symbol, interval, "RateLimited", "Finnhub (rate limited; history fallback: yfinance beta)"),
                _ => UnavailableCandle(symbol, interval, "Unavailable", "Finnhub (unavailable; history fallback: yfinance beta)")
            };
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            _logger.LogWarning(ex, "Finnhub candle failed for {Symbol}; degrading gracefully", symbol);
            return UnavailableCandle(symbol, interval, "Unavailable", "Finnhub (error; history fallback: yfinance beta)");
        }
    }

    public async Task<ProfileDto> GetProfileAsync(string symbol, CancellationToken cancellationToken = default)
    {
        if (!HasKey()) { LogInvalidKeyOnce(); return new ProfileDto { Name = symbol, DataStatus = "InvalidApiKey", Provider = "Finnhub", ProviderSymbol = symbol }; }
        try
        {
            using var response = await _http.GetAsync(BuildUrl("/stock/profile2", ("symbol", symbol)), cancellationToken).ConfigureAwait(false);
            var status = await ClassifyAsync(response, cancellationToken).ConfigureAwait(false);
            return new ProfileDto { Name = symbol, DataStatus = status == FinnhubCallStatus.Ok ? "Realtime" : MapStatus(status), Provider = "Finnhub", ProviderSymbol = symbol, AsOfUtc = DateTimeOffset.UtcNow };
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            _logger.LogWarning(ex, "Finnhub profile failed for {Symbol}", symbol);
            return new ProfileDto { Name = symbol, DataStatus = "Unavailable", Provider = "Finnhub", ProviderSymbol = symbol };
        }
    }

    public async Task<NewsItemDto> GetNewsAsync(string symbol, CancellationToken cancellationToken = default)
    {
        if (!HasKey()) { LogInvalidKeyOnce(); return new NewsItemDto { Headline = "No news", DataStatus = "InvalidApiKey", Provider = "Finnhub", ProviderSymbol = symbol }; }
        try
        {
            using var response = await _http.GetAsync(BuildUrl("/company-news", ("symbol", symbol)), cancellationToken).ConfigureAwait(false);
            var status = await ClassifyAsync(response, cancellationToken).ConfigureAwait(false);
            return new NewsItemDto { Headline = status == FinnhubCallStatus.Ok ? "News available" : "No news", DataStatus = status == FinnhubCallStatus.Ok ? "Realtime" : MapStatus(status), Provider = "Finnhub", ProviderSymbol = symbol };
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            _logger.LogWarning(ex, "Finnhub news failed for {Symbol}", symbol);
            return new NewsItemDto { Headline = "No news", DataStatus = "Unavailable", Provider = "Finnhub", ProviderSymbol = symbol };
        }
    }

    public async Task<FinnhubCallStatus> VerifyQuoteAccessAsync(CancellationToken cancellationToken = default)
    {
        if (!HasKey())
        {
            LogInvalidKeyOnce();
            _logger.LogWarning("Finnhub quotes degraded (no valid key); history uses yfinance beta fallback");
            return FinnhubCallStatus.InvalidKey;
        }
        try
        {
            using var response = await _http.GetAsync(BuildUrl("/quote", ("symbol", "AAPL")), cancellationToken).ConfigureAwait(false);
            var status = await ClassifyAsync(response, cancellationToken).ConfigureAwait(false);
            switch (status)
            {
                case FinnhubCallStatus.Ok:
                    _logger.LogInformation("Finnhub quotes: VERIFIED");
                    break;
                case FinnhubCallStatus.InvalidKey:
                    _logger.LogWarning("Finnhub quotes degraded (invalid key); history uses yfinance beta fallback");
                    break;
                case FinnhubCallStatus.PremiumRequired:
                    _logger.LogWarning("Finnhub quote endpoint returned premium_required (unexpected); quotes degraded");
                    break;
                case FinnhubCallStatus.RateLimited:
                    _logger.LogWarning("Finnhub quote verification rate-limited; will retry later");
                    break;
                default:
                    _logger.LogWarning("Finnhub unreachable/unavailable during startup verification; quotes degraded");
                    break;
            }
            return status;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            _logger.LogWarning(ex, "Finnhub unreachable during startup verification; quotes degraded");
            return FinnhubCallStatus.Unavailable;
        }
    }

    private bool HasKey() => !string.IsNullOrWhiteSpace(_options.ApiKey);

    private string BuildUrl(string path, params (string key, string value)[] query)
    {
        var parts = new List<string>();
        foreach (var (key, value) in query)
            parts.Add($"{Uri.EscapeDataString(key)}={Uri.EscapeDataString(value)}");
        parts.Add($"token={Uri.EscapeDataString(_options.ApiKey ?? string.Empty)}");
        var q = string.Join("&", parts);
        var relative = path.TrimStart('/'); // keep BaseAddress path (e.g. /api/v1/)
        return $"{relative}?{q}";
    }

    private FinnhubCallStatus ClassifyFromBody(HttpStatusCode statusCode, string body)
    {
        if (statusCode == HttpStatusCode.Unauthorized)
            return FinnhubCallStatus.InvalidKey;
        if (statusCode == (HttpStatusCode)429)
            return FinnhubCallStatus.RateLimited;
        if (statusCode == HttpStatusCode.Forbidden)
            return FinnhubCallStatus.PremiumRequired;
        if ((int)statusCode >= 200 && (int)statusCode < 300)
        {
            if (body.Contains("\"error\"", StringComparison.OrdinalIgnoreCase) && body.Contains("api key", StringComparison.OrdinalIgnoreCase))
                return FinnhubCallStatus.InvalidKey;
            if (body.Contains("\"s\":\"no_data\"", StringComparison.OrdinalIgnoreCase))
                return FinnhubCallStatus.Unavailable;
            return FinnhubCallStatus.Ok;
        }
        if (body.Contains("premium", StringComparison.OrdinalIgnoreCase))
            return FinnhubCallStatus.PremiumRequired;
        return FinnhubCallStatus.Unavailable;
    }

    private async Task<FinnhubCallStatus> ClassifyAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var body = await SafeReadBodyAsync(response, cancellationToken).ConfigureAwait(false);
        var status = ClassifyFromBody(response.StatusCode, body);
        if (status == FinnhubCallStatus.InvalidKey) LogInvalidKeyOnce();
        return status;
    }

    private static async Task<string> SafeReadBodyAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try { return await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false); }
        catch { return string.Empty; }
    }

    private void LogInvalidKeyOnce()
    {
        if (Interlocked.Exchange(ref _invalidKeyLogged, 1) == 0)
            _logger.LogWarning("Finnhub key INVALID; disabling Finnhub calls for this run and falling back to yfinance beta");
    }

    private static decimal? TryReadQuotePriceFromBody(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("c", out var c) && c.TryGetDecimal(out var price) && price > 0)
                return price;
        }
        catch { /* degrade gracefully */ }
        return null;
    }

    private static async Task<decimal?> TryReadQuotePriceAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return TryReadQuotePriceFromBody(body);
        }
        catch { /* degrade gracefully */ }
        return null;
    }

    private static QuoteDto UnavailableQuote(string symbol, string status, string provider) => new()
    {
        Symbol = symbol,
        Price = 0,
        Currency = "USD",
        Exchange = "Unknown",
        AsOfUtc = DateTimeOffset.UtcNow,
        RetrievedAtUtc = DateTimeOffset.UtcNow,
        DataStatus = status,
        Provider = provider,
        ProviderSymbol = symbol
    };

    private static CandleDto UnavailableCandle(string symbol, string interval, string status, string provider) => new()
    {
        Symbol = symbol,
        Interval = interval,
        DataStatus = status,
        Provider = provider,
        ProviderSymbol = symbol,
        AsOfUtc = DateTimeOffset.UtcNow
    };

    private static string MapStatus(FinnhubCallStatus status) => status switch
    {
        FinnhubCallStatus.InvalidKey => "InvalidApiKey",
        FinnhubCallStatus.PremiumRequired => "PremiumRequired",
        FinnhubCallStatus.RateLimited => "RateLimited",
        FinnhubCallStatus.Ok => "Realtime",
        _ => "Unavailable"
    };
}

public enum FinnhubCallStatus
{
    Ok,
    InvalidKey,
    PremiumRequired,
    RateLimited,
    Unavailable
}
