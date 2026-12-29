using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PortfolioRisk.Application.MarketData.Candles;
using PortfolioRisk.Infrastructure.Persistence;

namespace PortfolioRisk.Infrastructure.MarketData.Candles;

public sealed class HistoryMarketDataOptions
{
    public string Provider { get; set; } = "yfinance"; // yfinance|twelvedata|finnhub
    public string[] FallbackOrder { get; set; } = ["yfinance"];
}

public sealed class TwelveDataOptions
{
    public string ApiKey { get; set; } = string.Empty;
    public string BaseUrl { get; set; } = "https://api.twelvedata.com";
    public int TimeoutSeconds { get; set; } = 15;
}

public sealed class CandleProviderRouter : ICandleProviderRouter
{
    private readonly IReadOnlyDictionary<string, ICandleProvider> _providers;
    private readonly HistoryMarketDataOptions _history;
    private readonly ILogger<CandleProviderRouter> _logger;

    public CandleProviderRouter(IEnumerable<ICandleProvider> providers, IOptions<HistoryMarketDataOptions> history, ILogger<CandleProviderRouter> logger)
    {
        _providers = providers.ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);
        _history = history.Value;
        _logger = logger;
    }

    public async Task<CandleSeries> GetDailyAsync(string symbol, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var order = BuildOrder();
        CandleSeries? last = null;
        foreach (var name in order)
        {
            if (!_providers.TryGetValue(name, out var provider)) continue;
            last = await provider.GetDailyAsync(symbol, from, to, ct).ConfigureAwait(false);
            if (last.Status == CandleSeriesStatus.Ok && last.Bars.Count > 0)
            {
                var quality = CandleSeriesQuality.Evaluate(last);
                if (quality.IsDegraded)
                {
                    _logger.LogWarning("Candle series degraded for {Symbol} from {Provider}: {Reason}", symbol, name, quality.Reason);
                    last = last with { Status = CandleSeriesStatus.Degraded, Reason = quality.Reason };
                }
                else
                {
                    return last;
                }
            }
            _logger.LogInformation("Candle provider {Provider} returned {Status} for {Symbol}; trying next", name, last.Status, symbol);
        }
        return last ?? new CandleSeries(symbol, _history.Provider, "eod", "USD", true, CandleSeriesStatus.Unavailable, Array.Empty<CandleBar>(), "no_provider_available");
    }

    private IEnumerable<string> BuildOrder()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(_history.Provider)) { seen.Add(_history.Provider); yield return _history.Provider; }
        foreach (var f in _history.FallbackOrder ?? [])
        {
            if (!string.IsNullOrWhiteSpace(f) && seen.Add(f)) yield return f;
        }
        // safe final fallback
        if (seen.Add("yfinance")) yield return "yfinance";
    }
}

public static class CandleSeriesQuality
{
    public sealed record Result(bool IsDegraded, string? Reason);

    public static Result Evaluate(CandleSeries series, int minBars = 20, double maxDuplicateDateRatio = 0.05, double minReturnStd = 1e-5, double maxZeroReturnRatio = 0.80)
    {
        if (series.Bars.Count < minBars)
            return new Result(true, $"insufficient_bars:{series.Bars.Count}<{minBars}");

        var dates = series.Bars.Select(b => b.Date).ToList();
        var distinct = dates.Distinct().Count();
        var duplicateRatio = 1.0 - ((double)distinct / dates.Count);
        if (duplicateRatio > maxDuplicateDateRatio)
            return new Result(true, $"duplicate_dates_ratio:{duplicateRatio:F3}");

        var closes = series.Bars.Select(b => (double)b.Close).ToList();
        if (closes.Any(c => c <= 0))
            return new Result(true, "non_positive_close");

        var returns = new List<double>(closes.Count - 1);
        for (int i = 1; i < closes.Count; i++)
        {
            var prev = closes[i - 1];
            if (prev == 0) return new Result(true, "zero_prev_close");
            returns.Add((closes[i] - prev) / prev);
        }

        if (returns.Count == 0)
            return new Result(true, "insufficient_returns");

        var zeroReturnRatio = returns.Count(r => Math.Abs(r) < 1e-12) / (double)returns.Count;
        if (zeroReturnRatio > maxZeroReturnRatio)
            return new Result(true, $"stale_flat_series:zero_return_ratio={zeroReturnRatio:F3}");

        var mean = returns.Average();
        var variance = returns.Sum(r => (r - mean) * (r - mean)) / Math.Max(1, returns.Count - 1);
        var std = Math.Sqrt(variance);
        if (std < minReturnStd)
            return new Result(true, $"near_zero_variance:return_std={std:E3}");

        return new Result(false, null);
    }

    /// <summary>
    /// Timestamp-preserving overload for intraday OHLCV (same thresholds as the EOD path).
    /// Does not collapse multiple bars on the same UTC date into duplicate dates.
    /// </summary>
    public static Result Evaluate(IReadOnlyList<(string TimestampUtc, decimal Close)> series, int minBars = 20, double maxDuplicateDateRatio = 0.05, double minReturnStd = 1e-5, double maxZeroReturnRatio = 0.80)
    {
        if (series.Count < minBars)
            return new Result(true, $"insufficient_bars:{series.Count}<{minBars}");

        var distinct = series.Select(p => p.TimestampUtc).Distinct(StringComparer.Ordinal).Count();
        var duplicateRatio = 1.0 - ((double)distinct / series.Count);
        if (duplicateRatio > maxDuplicateDateRatio)
            return new Result(true, $"duplicate_dates_ratio:{duplicateRatio:F3}");

        var closes = series.Select(p => (double)p.Close).ToList();
        if (closes.Any(c => c <= 0))
            return new Result(true, "non_positive_close");

        var returns = new List<double>(closes.Count - 1);
        for (int i = 1; i < closes.Count; i++)
        {
            var prev = closes[i - 1];
            if (prev == 0) return new Result(true, "zero_prev_close");
            returns.Add((closes[i] - prev) / prev);
        }
        if (returns.Count == 0)
            return new Result(true, "insufficient_returns");

        var zeroReturnRatio = returns.Count(r => Math.Abs(r) < 1e-12) / (double)returns.Count;
        if (zeroReturnRatio > maxZeroReturnRatio)
            return new Result(true, $"stale_flat_series:zero_return_ratio={zeroReturnRatio:F3}");

        var mean = returns.Average();
        var variance = returns.Sum(r => (r - mean) * (r - mean)) / Math.Max(1, returns.Count - 1);
        var std = Math.Sqrt(variance);
        if (std < minReturnStd)
            return new Result(true, $"near_zero_variance:return_std={std:E3}");

        return new Result(false, null);
    }
}

public sealed class YfinanceStoredCandleProvider(PortfolioRiskDbContext db) : ICandleProvider
{
    public string Name => "yfinance";

    public async Task<CandleSeries> GetDailyAsync(string symbol, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var rows = await db.DailyPrices.AsNoTracking()
            .Where(p => p.Ticker == symbol && p.Date >= from && p.Date <= to)
            .OrderBy(p => p.Date)
            .Select(p => new { p.Date, p.Open, p.High, p.Low, p.Close, p.Volume })
            .ToListAsync(ct).ConfigureAwait(false);

        if (rows.Count == 0)
            return new CandleSeries(symbol, Name, "eod", "USD", true, CandleSeriesStatus.Unavailable, Array.Empty<CandleBar>(), "no_stored_prices");

        var bars = rows.Select(r => new CandleBar(r.Date, r.Open ?? r.Close, r.High ?? r.Close, r.Low ?? r.Close, r.Close, (long)(r.Volume ?? 0m))).ToList();
        return new CandleSeries(symbol, Name, "eod", "USD", true, CandleSeriesStatus.Ok, bars);
    }
}

public sealed class FinnhubCandleProvider : ICandleProvider
{
    private readonly HttpClient _http;
    private readonly FinnhubMarketDataOptions _options;
    private readonly ILogger<FinnhubCandleProvider> _logger;
    public string Name => "finnhub";

    public FinnhubCandleProvider(IOptions<FinnhubMarketDataOptions> options, ILogger<FinnhubCandleProvider> logger, HttpClient? httpClient = null)
    {
        _options = options.Value;
        _logger = logger;
        _http = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(Math.Max(1, _options.TimeoutSeconds)) };
        if (_http.BaseAddress is null) _http.BaseAddress = new Uri(_options.BaseUrl.TrimEnd('/'), UriKind.Absolute);
    }

    public async Task<CandleSeries> GetDailyAsync(string symbol, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_options.ApiKey))
            return new CandleSeries(symbol, Name, "raw", "USD", true, CandleSeriesStatus.Unavailable, Array.Empty<CandleBar>(), "missing_api_key");
        if (!_options.CandlesEnabled)
        {
            _logger.LogInformation("Finnhub candles disabled/premium on free plan; returning PremiumRequired for {Symbol}", symbol);
            return new CandleSeries(symbol, Name, "raw", "USD", true, CandleSeriesStatus.PremiumRequired, Array.Empty<CandleBar>(), "candles_premium_or_disabled");
        }

        try
        {
            var fromUnix = new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).ToUnixTimeSeconds();
            var toUnix = new DateTimeOffset(to.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).ToUnixTimeSeconds();
            var url = $"/stock/candle?symbol={Uri.EscapeDataString(symbol)}&resolution=D&from={fromUnix}&to={toUnix}&token={Uri.EscapeDataString(_options.ApiKey)}";
            using var resp = await _http.GetAsync(url, ct).ConfigureAwait(false);
            if (resp.StatusCode == HttpStatusCode.Unauthorized)
                return new CandleSeries(symbol, Name, "raw", "USD", true, CandleSeriesStatus.Unavailable, Array.Empty<CandleBar>(), "invalid_api_key");
            if (resp.StatusCode == HttpStatusCode.Forbidden)
                return new CandleSeries(symbol, Name, "raw", "USD", true, CandleSeriesStatus.PremiumRequired, Array.Empty<CandleBar>(), "premium_required");
            if ((int)resp.StatusCode == 429)
                return new CandleSeries(symbol, Name, "raw", "USD", true, CandleSeriesStatus.RateLimited, Array.Empty<CandleBar>(), "rate_limited");
            var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                return new CandleSeries(symbol, Name, "raw", "USD", true, CandleSeriesStatus.Unavailable, Array.Empty<CandleBar>(), $"http_{(int)resp.StatusCode}");
            return ParseFinnhubCandles(symbol, body);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            _logger.LogWarning(ex, "Finnhub candle request failed for {Symbol}", symbol);
            return new CandleSeries(symbol, Name, "raw", "USD", true, CandleSeriesStatus.Unavailable, Array.Empty<CandleBar>(), "request_failed");
        }
    }

    internal static CandleSeries ParseFinnhubCandles(string symbol, string body)
    {
        using var doc = JsonDocument.Parse(body);
        if (doc.RootElement.TryGetProperty("s", out var s) && s.GetString() == "no_data")
            return new CandleSeries(symbol, "finnhub", "raw", "USD", true, CandleSeriesStatus.Unavailable, Array.Empty<CandleBar>(), "no_data");
        if (!doc.RootElement.TryGetProperty("c", out var closes) || closes.ValueKind != JsonValueKind.Array)
            return new CandleSeries(symbol, "finnhub", "raw", "USD", true, CandleSeriesStatus.Unavailable, Array.Empty<CandleBar>(), "invalid_payload");
        var t = doc.RootElement.GetProperty("t");
        var o = doc.RootElement.GetProperty("o");
        var h = doc.RootElement.GetProperty("h");
        var l = doc.RootElement.GetProperty("l");
        var v = doc.RootElement.TryGetProperty("v", out var vv) ? vv : default;
        var bars = new List<CandleBar>();
        for (int i = 0; i < closes.GetArrayLength(); i++)
        {
            var date = DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeSeconds(t[i].GetInt64()).UtcDateTime);
            bars.Add(new CandleBar(date, o[i].GetDecimal(), h[i].GetDecimal(), l[i].GetDecimal(), closes[i].GetDecimal(), v.ValueKind == JsonValueKind.Array ? (long)v[i].GetDecimal() : 0));
        }
        return new CandleSeries(symbol, "finnhub", "raw", "USD", true, CandleSeriesStatus.Ok, bars);
    }
}

public sealed class TwelveDataCandleProvider : ICandleProvider
{
    private readonly HttpClient _http;
    private readonly TwelveDataOptions _options;
    private readonly ILogger<TwelveDataCandleProvider> _logger;
    public string Name => "twelvedata";

    public TwelveDataCandleProvider(IOptions<TwelveDataOptions> options, ILogger<TwelveDataCandleProvider> logger, HttpClient? httpClient = null)
    {
        _options = options.Value;
        _logger = logger;
        _http = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(Math.Max(1, _options.TimeoutSeconds)) };
        if (_http.BaseAddress is null) _http.BaseAddress = new Uri(_options.BaseUrl.TrimEnd('/'), UriKind.Absolute);
    }

    public async Task<CandleSeries> GetDailyAsync(string symbol, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_options.ApiKey))
            return new CandleSeries(symbol, Name, "eod", "USD", true, CandleSeriesStatus.Unavailable, Array.Empty<CandleBar>(), "missing_api_key");
        try
        {
            var url = $"/time_series?symbol={Uri.EscapeDataString(symbol)}&interval=1day&start_date={from:yyyy-MM-dd}&end_date={to:yyyy-MM-dd}&apikey={Uri.EscapeDataString(_options.ApiKey)}&format=JSON";
            using var resp = await _http.GetAsync(url, ct).ConfigureAwait(false);
            var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if ((int)resp.StatusCode == 429 || body.Contains("\"code\":429", StringComparison.OrdinalIgnoreCase) || body.Contains("API credits", StringComparison.OrdinalIgnoreCase))
                return new CandleSeries(symbol, Name, "eod", "USD", true, CandleSeriesStatus.RateLimited, Array.Empty<CandleBar>(), "rate_limited");
            if (!resp.IsSuccessStatusCode)
                return new CandleSeries(symbol, Name, "eod", "USD", true, CandleSeriesStatus.Unavailable, Array.Empty<CandleBar>(), $"http_{(int)resp.StatusCode}");
            return ParseTwelveData(symbol, body);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            _logger.LogWarning(ex, "TwelveData candle request failed for {Symbol}", symbol);
            return new CandleSeries(symbol, Name, "eod", "USD", true, CandleSeriesStatus.Unavailable, Array.Empty<CandleBar>(), "request_failed");
        }
    }

    internal static CandleSeries ParseTwelveData(string symbol, string body)
    {
        using var doc = JsonDocument.Parse(body);
        if (doc.RootElement.TryGetProperty("status", out var st) && st.GetString() == "error")
        {
            var msg = doc.RootElement.TryGetProperty("message", out var m) ? m.GetString() : "error";
            if (msg?.Contains("api credit", StringComparison.OrdinalIgnoreCase) == true || msg?.Contains("limit", StringComparison.OrdinalIgnoreCase) == true)
                return new CandleSeries(symbol, "twelvedata", "eod", "USD", true, CandleSeriesStatus.RateLimited, Array.Empty<CandleBar>(), msg);
            return new CandleSeries(symbol, "twelvedata", "eod", "USD", true, CandleSeriesStatus.Unavailable, Array.Empty<CandleBar>(), msg);
        }
        if (!doc.RootElement.TryGetProperty("values", out var values) || values.ValueKind != JsonValueKind.Array)
            return new CandleSeries(symbol, "twelvedata", "eod", "USD", true, CandleSeriesStatus.Unavailable, Array.Empty<CandleBar>(), "invalid_payload");
        var bars = new List<CandleBar>();
        foreach (var v in values.EnumerateArray())
        {
            var date = DateOnly.Parse(v.GetProperty("datetime").GetString()!, CultureInfo.InvariantCulture);
            bars.Add(new CandleBar(date,
                decimal.Parse(v.GetProperty("open").GetString()!, CultureInfo.InvariantCulture),
                decimal.Parse(v.GetProperty("high").GetString()!, CultureInfo.InvariantCulture),
                decimal.Parse(v.GetProperty("low").GetString()!, CultureInfo.InvariantCulture),
                decimal.Parse(v.GetProperty("close").GetString()!, CultureInfo.InvariantCulture),
                v.TryGetProperty("volume", out var vol) && long.TryParse(vol.GetString(), out var vv) ? vv : 0));
        }
        bars.Sort((a, b) => a.Date.CompareTo(b.Date));
        return new CandleSeries(symbol, "twelvedata", "eod", "USD", true, CandleSeriesStatus.Ok, bars);
    }
}
