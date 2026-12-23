using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PortfolioRisk.Application.MarketData.Candles;
using PortfolioRisk.Infrastructure.MarketData;
using PortfolioRisk.Infrastructure.MarketData.Candles;
using Xunit;

namespace PortfolioRisk.Infrastructure.Tests;

public sealed class CandleProviderRouterTests
{
    [Fact]
    public async Task Finnhub_403_falls_back_to_twelvedata_source_is_twelvedata()
    {
        var finnhub = new FinnhubCandleProvider(
            Options.Create(new FinnhubMarketDataOptions { ApiKey = "k", BaseUrl = "https://finnhub.io/api/v1", CandlesEnabled = true }),
            NullLogger<FinnhubCandleProvider>.Instance,
            new HttpClient(new StubHandler(_ => Json(HttpStatusCode.Forbidden, "{\"error\":\"premium\"}")))
            { BaseAddress = new Uri("https://finnhub.io/api/v1") });

        var twelvedata = new TwelveDataCandleProvider(
            Options.Create(new TwelveDataOptions { ApiKey = "k", BaseUrl = "https://api.twelvedata.com" }),
            NullLogger<TwelveDataCandleProvider>.Instance,
            new HttpClient(new StubHandler(_ => Json(HttpStatusCode.OK, TwelveDataOkBody())))
            { BaseAddress = new Uri("https://api.twelvedata.com") });

        var router = new CandleProviderRouter(new ICandleProvider[] { finnhub, twelvedata },
            Options.Create(new HistoryMarketDataOptions { Provider = "finnhub", FallbackOrder = ["twelvedata", "yfinance"] }),
            NullLogger<CandleProviderRouter>.Instance);

        var result = await router.GetDailyAsync("AAPL", new DateOnly(2024, 1, 1), new DateOnly(2024, 1, 10));

        result.Status.Should().Be(CandleSeriesStatus.Ok);
        result.Source.Should().Be("twelvedata");
        result.Bars.Should().NotBeEmpty();
        result.DelayedFlag.Should().BeTrue();
    }

    [Fact]
    public async Task TwelveData_429_falls_back_to_yfinance_no_crash()
    {
        var twelvedata = new TwelveDataCandleProvider(
            Options.Create(new TwelveDataOptions { ApiKey = "k", BaseUrl = "https://api.twelvedata.com" }),
            NullLogger<TwelveDataCandleProvider>.Instance,
            new HttpClient(new StubHandler(_ => Json((HttpStatusCode)429, "{\"code\":429,\"message\":\"api credits limit\"}")))
            { BaseAddress = new Uri("https://api.twelvedata.com") });

        var yfinance = new FakeProvider("yfinance", new CandleSeries("AAPL", "yfinance", "eod", "USD", true, CandleSeriesStatus.Ok,
            MakeBars(25, startPrice: 100m, step: 1m)));

        var router = new CandleProviderRouter(new ICandleProvider[] { twelvedata, yfinance },
            Options.Create(new HistoryMarketDataOptions { Provider = "twelvedata", FallbackOrder = ["yfinance"] }),
            NullLogger<CandleProviderRouter>.Instance);

        var result = await router.GetDailyAsync("AAPL", new DateOnly(2024, 1, 1), new DateOnly(2024, 1, 10));

        result.Status.Should().Be(CandleSeriesStatus.Ok);
        result.Source.Should().Be("yfinance");
        result.Bars.Should().HaveCount(25);
    }

    [Fact]
    public async Task Selected_provider_200_source_matches_and_delayed_flag_set()
    {
        var twelvedata = new TwelveDataCandleProvider(
            Options.Create(new TwelveDataOptions { ApiKey = "k", BaseUrl = "https://api.twelvedata.com" }),
            NullLogger<TwelveDataCandleProvider>.Instance,
            new HttpClient(new StubHandler(_ => Json(HttpStatusCode.OK, TwelveDataOkBody())))
            { BaseAddress = new Uri("https://api.twelvedata.com") });

        var router = new CandleProviderRouter(new ICandleProvider[] { twelvedata },
            Options.Create(new HistoryMarketDataOptions { Provider = "twelvedata", FallbackOrder = ["yfinance"] }),
            NullLogger<CandleProviderRouter>.Instance);

        var result = await router.GetDailyAsync("AAPL", new DateOnly(2024, 1, 1), new DateOnly(2024, 1, 10));

        result.Status.Should().Be(CandleSeriesStatus.Ok);
        result.Source.Should().Be("twelvedata");
        result.DelayedFlag.Should().BeTrue();
        result.Bars.Should().NotBeEmpty();
    }

    [Fact]
    public async Task Finnhub_candles_disabled_returns_premium_required()
    {
        var handler = new StubHandler(_ => Json(HttpStatusCode.OK, "{}"));
        var finnhub = new FinnhubCandleProvider(
            Options.Create(new FinnhubMarketDataOptions { ApiKey = "k", BaseUrl = "https://finnhub.io/api/v1", CandlesEnabled = false }),
            NullLogger<FinnhubCandleProvider>.Instance,
            new HttpClient(handler) { BaseAddress = new Uri("https://finnhub.io/api/v1") });

        var result = await finnhub.GetDailyAsync("AAPL", new DateOnly(2024, 1, 1), new DateOnly(2024, 1, 10));

        result.Status.Should().Be(CandleSeriesStatus.PremiumRequired);
        result.Source.Should().Be("finnhub");
        handler.RequestCount.Should().Be(0);
    }

    private static string TwelveDataOkBody()
    {
        var days = Enumerable.Range(1, 25).Select(i =>
            $"{{\"datetime\":\"2024-01-{i:00}\",\"open\":\"{100 + i}\",\"high\":\"{101 + i}\",\"low\":\"{99 + i}\",\"close\":\"{100 + i + (i % 3 == 0 ? 2 : -1)}\",\"volume\":\"1000\"}}");
        return "{\"meta\":{\"symbol\":\"AAPL\"},\"values\":[" + string.Join(",", days) + "]}";
    }

    [Fact]
    public async Task Flat_stale_series_is_flagged_degraded_and_not_scored()
    {
        // perfectly linear synthetic series (constant return, near-zero variance) => degraded
        var flatBars = Enumerable.Range(1, 60).Select(i =>
            new CandleBar(new DateOnly(2026, 1, 1).AddDays(i - 1), 200m, 200m, 200m, 200m + (i * 0.1m), 1000)).ToList();
        // make it exactly linear constant step down like the polluted DB case
        flatBars = Enumerable.Range(1, 60).Select(i =>
            new CandleBar(new DateOnly(2026, 10, 1).AddDays(i - 1), 206m - (i * 0.1m), 206m - (i * 0.1m), 206m - (i * 0.1m), 206m - (i * 0.1m), 1000)).ToList();

        var yfinance = new FakeProvider("yfinance", new CandleSeries("AAPL", "yfinance", "eod", "USD", true, CandleSeriesStatus.Ok, flatBars));
        var twelvedata = new FakeProvider("twelvedata", new CandleSeries("AAPL", "twelvedata", "eod", "USD", true, CandleSeriesStatus.Ok, MakeBars(60, 100m, 1m)));

        var router = new CandleProviderRouter(new ICandleProvider[] { yfinance, twelvedata },
            Options.Create(new HistoryMarketDataOptions { Provider = "yfinance", FallbackOrder = ["twelvedata"] }),
            NullLogger<CandleProviderRouter>.Instance);

        var result = await router.GetDailyAsync("AAPL", new DateOnly(2026, 10, 1), new DateOnly(2026, 12, 22));

        // flat yfinance series must be rejected; router should prefer healthy twelvedata
        result.Status.Should().Be(CandleSeriesStatus.Ok);
        result.Source.Should().Be("twelvedata");
        result.Reason.Should().BeNull();
    }

    [Fact]
    public void Quality_gate_flags_flat_linear_series()
    {
        var flatBars = Enumerable.Range(1, 60).Select(i =>
            new CandleBar(new DateOnly(2026, 10, 1).AddDays(i - 1), 206m - (i * 0.1m), 206m - (i * 0.1m), 206m - (i * 0.1m), 206m - (i * 0.1m), 1000)).ToList();
        var series = new CandleSeries("AAPL", "yfinance", "eod", "USD", true, CandleSeriesStatus.Ok, flatBars);

        var q = CandleSeriesQuality.Evaluate(series);

        q.IsDegraded.Should().BeTrue();
        q.Reason.Should().Contain("near_zero_variance");
    }

    private static List<CandleBar> MakeBars(int count, decimal startPrice, decimal step)
    {
        var bars = new List<CandleBar>(count);
        var price = startPrice;
        for (int i = 0; i < count; i++)
        {
            // vary returns so it's not flat
            var move = (i % 4 == 0) ? step : (i % 4 == 1) ? -step * 0.5m : (i % 4 == 2) ? step * 0.8m : -step * 0.3m;
            price = Math.Max(1m, price + move);
            bars.Add(new CandleBar(new DateOnly(2024, 1, 1).AddDays(i), price - 0.2m, price + 0.2m, price - 0.5m, price, 1000));
        }
        return bars;
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) => new(status)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json")
    };

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public int RequestCount { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestCount++;
            return Task.FromResult(responder(request));
        }
    }

    private sealed class FakeProvider(string name, CandleSeries result) : ICandleProvider
    {
        public string Name => name;
        public Task<CandleSeries> GetDailyAsync(string symbol, DateOnly from, DateOnly to, CancellationToken ct = default) => Task.FromResult(result);
    }
}
