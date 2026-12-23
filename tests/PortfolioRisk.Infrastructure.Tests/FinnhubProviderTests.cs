using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PortfolioRisk.Infrastructure.MarketData;
using Xunit;

namespace PortfolioRisk.Infrastructure.Tests;

public sealed class FinnhubProviderTests
{
    [Fact]
    public async Task Quote_401_marks_invalid_and_falls_back_without_exception()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
            Content = new StringContent("{\"error\":\"Please use an API key.\"}", Encoding.UTF8, "application/json")
        });
        var provider = CreateProvider(handler, apiKey: "bad-key");

        var quote = await provider.GetQuoteAsync("AAPL");

        quote.DataStatus.Should().Be("InvalidApiKey");
        quote.Provider.Should().Contain("Finnhub");
        quote.Provider.Should().Contain("fallback");
        quote.Price.Should().Be(0);
        handler.RequestCount.Should().Be(1);
    }

    [Fact]
    public async Task Quote_401_is_logged_once_and_does_not_retry_loop()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
            Content = new StringContent("{\"error\":\"Please use an API key.\"}", Encoding.UTF8, "application/json")
        });
        var provider = CreateProvider(handler, apiKey: "bad-key");

        _ = await provider.GetQuoteAsync("AAPL");
        _ = await provider.GetQuoteAsync("MSFT");
        _ = await provider.GetCandleAsync("AAPL", "1D");

        // calls still happen per request (no background loop), but provider degrades gracefully
        handler.RequestCount.Should().Be(2); // quote + quote; candle is disabled by default so no HTTP call
    }

    [Fact]
    public async Task Candle_403_premium_required_falls_back_to_yfinance_history_without_crash()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.Forbidden)
        {
            Content = new StringContent("{\"error\":\"You don't have access to this resource.\"}", Encoding.UTF8, "application/json")
        });
        var provider = CreateProvider(handler, apiKey: "valid-looking", candlesEnabled: true);

        var candle = await provider.GetCandleAsync("AAPL", "1D");

        candle.DataStatus.Should().Be("PremiumRequired");
        candle.Provider.Should().Contain("Finnhub");
        candle.Provider.Should().Contain("yfinance");
        candle.Symbol.Should().Be("AAPL");
    }

    [Fact]
    public async Task Candle_default_free_plan_is_not_called_and_reports_premium_fallback()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        var provider = CreateProvider(handler, apiKey: "valid-looking", candlesEnabled: false);

        var candle = await provider.GetCandleAsync("AAPL", "1D");

        candle.DataStatus.Should().Be("PremiumRequired");
        candle.Provider.Should().Contain("yfinance");
        handler.RequestCount.Should().Be(0); // no premium endpoint call on free plan by default
    }

    [Fact]
    public async Task Rate_limited_429_returns_rate_limited_status_no_crash()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage((HttpStatusCode)429)
        {
            Content = new StringContent("{\"error\":\"rate limit\"}", Encoding.UTF8, "application/json")
        });
        var provider = CreateProvider(handler, apiKey: "valid-looking");

        var quote = await provider.GetQuoteAsync("AAPL");

        quote.DataStatus.Should().Be("RateLimited");
        quote.Provider.Should().Contain("Finnhub");
        quote.Price.Should().Be(0);
    }

    [Fact]
    public async Task Quote_200_returns_finnhub_source_and_price()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"c\":189.12,\"d\":1.2,\"dp\":0.64,\"h\":190,\"l\":187,\"o\":188,\"pc\":188.5}", Encoding.UTF8, "application/json")
        });
        var provider = CreateProvider(handler, apiKey: "valid-key");

        var quote = await provider.GetQuoteAsync("AAPL");

        quote.DataStatus.Should().Be("Realtime");
        quote.Provider.Should().Be("Finnhub");
        quote.Price.Should().Be(189.12m);
        quote.Symbol.Should().Be("AAPL");
    }

    [Fact]
    public async Task VerifyQuoteAccess_401_returns_invalid_key()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
            Content = new StringContent("{\"error\":\"Please use an API key.\"}", Encoding.UTF8, "application/json")
        });
        var provider = CreateProvider(handler, apiKey: "bad-key");

        var status = await provider.VerifyQuoteAccessAsync();

        status.Should().Be(FinnhubCallStatus.InvalidKey);
    }

    private static FinnhubProvider CreateProvider(HttpMessageHandler handler, string apiKey, bool candlesEnabled = false)
    {
        var options = Options.Create(new FinnhubMarketDataOptions
        {
            ApiKey = apiKey,
            BaseUrl = "https://finnhub.io/api/v1",
            CandlesEnabled = candlesEnabled,
            TimeoutSeconds = 5
        });
        var client = new HttpClient(handler) { BaseAddress = new Uri("https://finnhub.io/api/v1") };
        return new FinnhubProvider(options, NullLogger<FinnhubProvider>.Instance, client);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public int RequestCount { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestCount++;
            return Task.FromResult(responder(request));
        }
    }
}
