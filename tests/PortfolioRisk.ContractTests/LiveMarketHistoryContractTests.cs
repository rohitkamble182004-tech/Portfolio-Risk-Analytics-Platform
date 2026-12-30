using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;
using PortfolioRisk.Api.Clients;
using PortfolioRisk.Application.Authentication;
using PortfolioRisk.Application.Authorization;
using Xunit;

namespace PortfolioRisk.ContractTests;

public sealed class LiveMarketHistoryContractTests
{
    private static readonly Guid UserId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid OrganizationId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private static WebApplicationFactory<Program> CreateFactory(ILiveMarketDataProxy proxy) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(web =>
        {
            web.UseEnvironment("Development");
            web.ConfigureServices(services =>
            {
                services.RemoveAll<ILiveMarketDataProxy>();
                services.AddSingleton(proxy);
                var permissions = Substitute.For<IPermissionService>();
                permissions.GetPermissionsAsync(Arg.Any<Guid>(), Arg.Any<Guid>()).Returns(PermissionConstants.All);
                permissions.GetRolesAsync(Arg.Any<Guid>(), Arg.Any<Guid>()).Returns([RoleNames.OrganizationOwner]);
                services.RemoveAll<IPermissionService>();
                services.AddSingleton(permissions);
                var session = Substitute.For<ISessionValidator>();
                session.ValidateAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns(true);
                services.RemoveAll<ISessionValidator>();
                services.AddSingleton(session);
            });
        });

    private static HttpClient AuthenticatedClient(WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient();
        var tokens = factory.Services.GetRequiredService<ITokenService>();
        var access = tokens.CreateAccessToken(new AccessTokenRequest(
            UserId, OrganizationId, "market@example.com", "stamp",
            [RoleNames.OrganizationOwner], PermissionConstants.All, Guid.NewGuid(), DateTimeOffset.UtcNow)).Value;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", access);
        return client;
    }

    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static string BuildCandles(bool flat)
    {
        var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var items = Enumerable.Range(0, 30).Select(i =>
        {
            var close = flat ? 100.0 : 100.0 + i * 0.5 + (i % 3) * 0.7;
            return $"{{\"t\":\"{start.AddDays(i):yyyy-MM-ddTHH:mm:ssZ}\",\"o\":{close - 0.2},\"h\":{close + 0.4},\"l\":{close - 0.4},\"c\":{close},\"v\":1000}}";
        });
        return "[" + string.Join(",", items) + "]";
    }

    [Fact]
    public async Task History_endpoint_returns_ok_contract_for_quality_ohlcv()
    {
        var proxy = Substitute.For<ILiveMarketDataProxy>();
        proxy.GetAsync(Arg.Any<string>(), OrganizationId, Arg.Any<CancellationToken>(), Arg.Any<(string, string)[]>())
            .Returns(Parse($"{{\"symbol\":\"AAPL\",\"interval\":\"1d\",\"range\":\"1y\",\"status\":\"ok\",\"source\":\"twelvedata\",\"provider\":\"twelvedata\",\"delayed\":true,\"quality\":{{\"isDegraded\":false,\"reason\":null}},\"candles\":{BuildCandles(false)},\"attempts\":[]}}"));

        using var factory = CreateFactory(proxy);
        using var client = AuthenticatedClient(factory);
        var response = await client.GetAsync("/api/market/history/AAPL?interval=1d&range=1y");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        root.GetProperty("status").GetString().Should().Be("ok");
        root.GetProperty("delayed").GetBoolean().Should().BeTrue();
        root.GetProperty("source").GetString().Should().Be("twelvedata");
        var candles = root.GetProperty("candles");
        candles.GetArrayLength().Should().Be(30);
        candles[0].TryGetProperty("t", out _).Should().BeTrue();
        candles[0].TryGetProperty("o", out _).Should().BeTrue();
        candles[0].TryGetProperty("h", out _).Should().BeTrue();
        candles[0].TryGetProperty("l", out _).Should().BeTrue();
        candles[0].TryGetProperty("c", out _).Should().BeTrue();
        candles[0].TryGetProperty("v", out _).Should().BeTrue();
    }

    [Fact]
    public async Task History_endpoint_rejects_flat_degraded_series_even_if_upstream_says_ok()
    {
        var proxy = Substitute.For<ILiveMarketDataProxy>();
        proxy.GetAsync(Arg.Any<string>(), OrganizationId, Arg.Any<CancellationToken>(), Arg.Any<(string, string)[]>())
            .Returns(Parse($"{{\"symbol\":\"AAPL\",\"interval\":\"1d\",\"status\":\"ok\",\"source\":\"flat\",\"delayed\":true,\"quality\":{{\"isDegraded\":false,\"reason\":null}},\"candles\":{BuildCandles(true)},\"attempts\":[]}}"));

        using var factory = CreateFactory(proxy);
        using var client = AuthenticatedClient(factory);
        var response = await client.GetAsync("/api/market/history/AAPL?interval=1d&range=1y");

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        doc.RootElement.GetProperty("status").GetString().Should().Be("insufficient_data");
        doc.RootElement.GetProperty("quality").GetProperty("isDegraded").GetBoolean().Should().BeTrue();
        doc.RootElement.GetProperty("candles").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task History_endpoint_propagates_premium_required_without_fabricating_candles()
    {
        var proxy = Substitute.For<ILiveMarketDataProxy>();
        proxy.GetAsync(Arg.Any<string>(), OrganizationId, Arg.Any<CancellationToken>(), Arg.Any<(string, string)[]>())
            .Returns(Parse("{\"symbol\":\"AAPL\",\"interval\":\"1d\",\"status\":\"premium_required\",\"reason\":\"finnhub_candles_premium_required\",\"candles\":[],\"attempts\":[]}"));

        using var factory = CreateFactory(proxy);
        using var client = AuthenticatedClient(factory);
        var response = await client.GetAsync("/api/market/history/AAPL?interval=1d&provider=finnhub");

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        doc.RootElement.GetProperty("status").GetString().Should().Be("premium_required");
        doc.RootElement.GetProperty("candles").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task History_endpoint_accepts_intraday_bars_sharing_a_utc_date()
    {
        var start = new DateTime(2026, 1, 1, 9, 30, 0, DateTimeKind.Utc);
        var items = Enumerable.Range(0, 20).Select(i =>
        {
            var close = 100.0 + i * 0.5 + (i % 3) * 0.7;
            return $"{{\"t\":\"{start.AddMinutes(i * 30):yyyy-MM-ddTHH:mm:ssZ}\",\"o\":{close - 0.2},\"h\":{close + 0.4},\"l\":{close - 0.4},\"c\":{close},\"v\":1000}}";
        });
        var proxy = Substitute.For<ILiveMarketDataProxy>();
        proxy.GetAsync(Arg.Any<string>(), OrganizationId, Arg.Any<CancellationToken>(), Arg.Any<(string, string)[]>())
            .Returns(Parse($"{{\"symbol\":\"AAPL\",\"interval\":\"1h\",\"status\":\"ok\",\"source\":\"twelvedata\",\"delayed\":true,\"quality\":{{\"isDegraded\":false,\"reason\":null}},\"candles\":[{string.Join(",", items)}],\"attempts\":[]}}"));

        using var factory = CreateFactory(proxy);
        using var client = AuthenticatedClient(factory);
        var response = await client.GetAsync("/api/market/history/AAPL?interval=1h&range=1d");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        doc.RootElement.GetProperty("candles").GetArrayLength().Should().Be(20);
    }

    [Fact]
    public async Task History_endpoint_requires_authentication()
    {
        using var factory = CreateFactory(Substitute.For<ILiveMarketDataProxy>());
        using var client = factory.CreateClient();
        var response = await client.GetAsync("/api/market/history/AAPL?interval=1d&range=1y");
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task History_endpoint_accepts_supported_interval_and_range_and_forwards_query()
    {
        var proxy = Substitute.For<ILiveMarketDataProxy>();
        proxy.GetAsync(Arg.Any<string>(), OrganizationId, Arg.Any<CancellationToken>(), Arg.Any<(string, string)[]>())
            .Returns(Parse($"{{\"symbol\":\"AAPL\",\"interval\":\"1d\",\"range\":\"3mo\",\"status\":\"ok\",\"source\":\"twelvedata\",\"provider\":\"twelvedata\",\"delayed\":true,\"quality\":{{\"isDegraded\":false,\"reason\":null}},\"candles\":{BuildCandles(false)},\"attempts\":[]}}"));

        using var factory = CreateFactory(proxy);
        using var client = AuthenticatedClient(factory);
        var response = await client.GetAsync("/api/market/history/AAPL?interval=1d&range=3mo");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        await proxy.Received(1).GetAsync(
            "history/AAPL",
            OrganizationId,
            Arg.Any<CancellationToken>(),
            Arg.Is<(string, string)[]>(q =>
                q.Any(x => x.Item1 == "interval" && x.Item2 == "1d") &&
                q.Any(x => x.Item1 == "range" && x.Item2 == "3mo")));
    }

    [Fact]
    public async Task History_endpoint_returns_problem_details_for_invalid_interval()
    {
        var proxy = Substitute.For<ILiveMarketDataProxy>();
        using var factory = CreateFactory(proxy);
        using var client = AuthenticatedClient(factory);

        var response = await client.GetAsync("/api/market/history/AAPL?interval=banana&range=3mo");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        root.GetProperty("title").GetString().Should().NotBeNullOrWhiteSpace();
        root.GetProperty("errors").GetProperty("interval")[0].GetString().Should().Contain("banana");
        await proxy.DidNotReceiveWithAnyArgs().GetAsync(default!, default, default);
    }

    [Fact]
    public async Task History_endpoint_returns_problem_details_for_invalid_range()
    {
        var proxy = Substitute.For<ILiveMarketDataProxy>();
        using var factory = CreateFactory(proxy);
        using var client = AuthenticatedClient(factory);

        var response = await client.GetAsync("/api/market/history/AAPL?interval=1d&range=99y");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        root.GetProperty("title").GetString().Should().NotBeNullOrWhiteSpace();
        root.GetProperty("errors").GetProperty("range")[0].GetString().Should().Contain("99y");
        await proxy.DidNotReceiveWithAnyArgs().GetAsync(default!, default, default);
    }

    [Fact]
    public async Task Quote_symbols_and_providers_endpoints_proxy_successfully()
    {
        var proxy = Substitute.For<ILiveMarketDataProxy>();
        proxy.GetAsync(Arg.Any<string>(), OrganizationId, Arg.Any<CancellationToken>(), Arg.Any<(string, string)[]>())
            .Returns(call =>
            {
                var path = call.ArgAt<string>(0);
                return path switch
                {
                    "quote/AAPL" => Parse("{\"symbol\":\"AAPL\",\"price\":345.67,\"status\":\"ok\",\"source\":\"finnhub\",\"delayed\":true}"),
                    "symbols" => Parse("{\"query\":\"AA\",\"source\":\"finnhub\",\"results\":[{\"symbol\":\"AAPL\"}]}"),
                    "providers" => Parse("{\"providers\":[{\"name\":\"finnhub\",\"supportedIntervals\":[\"1d\"]}],\"streaming\":false}"),
                    _ => (JsonElement?)null
                };
            });

        using var factory = CreateFactory(proxy);
        using var client = AuthenticatedClient(factory);

        var quote = await client.GetAsync("/api/market/quote/AAPL");
        quote.StatusCode.Should().Be(HttpStatusCode.OK);
        using var q = JsonDocument.Parse(await quote.Content.ReadAsStringAsync());
        q.RootElement.GetProperty("delayed").GetBoolean().Should().BeTrue();

        var symbols = await client.GetAsync("/api/market/symbols?q=AA");
        symbols.StatusCode.Should().Be(HttpStatusCode.OK);

        var providers = await client.GetAsync("/api/market/providers");
        providers.StatusCode.Should().Be(HttpStatusCode.OK);
        using var p = JsonDocument.Parse(await providers.Content.ReadAsStringAsync());
        p.RootElement.GetProperty("streaming").GetBoolean().Should().BeFalse();
        p.RootElement.GetProperty("providers")[0].GetProperty("supportedIntervals").GetArrayLength().Should().Be(1);
    }
}
