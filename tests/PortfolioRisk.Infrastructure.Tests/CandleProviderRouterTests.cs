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
            [new CandleBar(new DateOnly(2024, 1, 2), 1, 2, 0.5m, 1.5m, 100)]));

        var router = new CandleProviderRouter(new ICandleProvider[] { twelvedata, yfinance },
            Options.Create(new HistoryMarketDataOptions { Provider = "twelvedata", FallbackOrder = ["yfinance"] }),
            NullLogger<CandleProviderRouter>.Instance);

        var result = await router.GetDailyAsync("AAPL", new DateOnly(2024, 1, 1), new DateOnly(2024, 1, 10));

        result.Status.Should().Be(CandleSeriesStatus.Ok);
        result.Source.Should().Be("yfinance");
        result.Bars.Should().HaveCount(1);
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

    private static string TwelveDataOkBody() => "{\"meta\":{\"symbol\":\"AAPL\"},\"values\":[{\"datetime\":\"2024-01-02\",\"open\":\"100\",\"high\":\"110\",\"low\":\"90\",\"close\":\"105\",\"volume\":\"1000\"},{\"datetime\":\"2024-01-03\",\"open\":\"105\",\"high\":\"115\",\"low\":\"95\",\"close\":\"108\",\"volume\":\"1200\"}]}";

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
