using System.Net.Http.Headers;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;
using PortfolioRisk.Api.Valuation;
using PortfolioRisk.Application.Authentication;
using PortfolioRisk.Application.Authorization;
using PortfolioRisk.Application.PortfolioValuation;
using PortfolioRisk.Application.PortfolioManagement;
using PortfolioRisk.Domain;
using Xunit;

namespace PortfolioRisk.ContractTests;

public sealed class PortfolioValuationHubContractTests
{
    private static readonly Guid UserId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid OrgId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid OtherOrgId = Guid.Parse("33333333-3333-3333-3333-333333333333");

    private static WebApplicationFactory<Program> CreateFactory(IPortfolioRepository repo)
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(web =>
        {
            web.UseEnvironment("Development");
            web.ConfigureServices(services =>
            {
                services.RemoveAll<IPortfolioRepository>();
                services.AddSingleton(repo);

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
    }

    private static string MakeToken(WebApplicationFactory<Program> factory)
    {
        var tokens = factory.Services.GetRequiredService<ITokenService>();
        return tokens.CreateAccessToken(new AccessTokenRequest(
            UserId, OrgId, "hub@example.com", "stamp",
            [RoleNames.OrganizationOwner], PermissionConstants.All, Guid.NewGuid(), DateTimeOffset.UtcNow)).Value;
    }

    [Fact]
    public async Task Owned_portfolio_receives_portfolioValue_push_after_price_update()
    {
        var portfolioId = Guid.NewGuid();
        var portfolio = Portfolio.Create(OrgId, "Hub Test", null, "USD", null, DateTimeOffset.UtcNow);
        typeof(Portfolio).GetProperty("Id")!.SetValue(portfolio, portfolioId);
        portfolio.Holdings.Add(Holding.Create(portfolioId, OrgId, "BTC-USD", 0.5m, 40000m));

        var repo = Substitute.For<IPortfolioRepository>();
        repo.FindAsync(portfolioId, OrgId, Arg.Any<CancellationToken>()).Returns(portfolio);
        repo.FindAsync(portfolioId, Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(call => (Guid)call[1] == OrgId ? portfolio : null);
        repo.ListByHoldingTickerAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(new List<Portfolio> { portfolio });

        using var factory = CreateFactory(repo);
        var token = MakeToken(factory);
        var tracker = factory.Services.GetRequiredService<PortfolioValuationTracker>();

        var tcs = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(factory.Server.BaseAddress, "/hubs/portfolio"), o =>
            {
                o.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                o.AccessTokenProvider = () => Task.FromResult<string?>(token);
            })
            .Build();

        connection.On<JsonElement>("portfolioValue", payload => tcs.TrySetResult(payload.Clone()));

        await connection.StartAsync();
        await connection.InvokeAsync<object>("SubscribePortfolio", portfolioId);

        // push price into tracker and advance past debounce window
        await tracker.OnMarketPriceAsync("BTC-USD", 50000m, DateTimeOffset.UtcNow, "binance", delayed: false, quoteAsset: "USDT");
        // debounce default is 1000ms; wait past it
        await Task.Delay(1500);

        var received = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

        received.GetProperty("portfolioId").GetGuid().Should().Be(portfolioId);
        received.GetProperty("freshness").GetString().Should().Be("live");
        received.GetProperty("delayed").GetBoolean().Should().BeFalse();
        received.GetProperty("quoteAsset").GetString().Should().Be("USDT");
        received.GetProperty("marketValue").GetDecimal().Should().Be(25000m);
    }

    [Fact]
    public async Task Two_tenants_receive_only_their_own_portfolio_valuation()
    {
        var userA = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
        var userB = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000001");
        var orgA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        var orgB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

        var portfolioA = Portfolio.Create(orgA, "A", null, "USD", null, DateTimeOffset.UtcNow);
        var portfolioB = Portfolio.Create(orgB, "B", null, "USD", null, DateTimeOffset.UtcNow);
        var idA = Guid.NewGuid();
        var idB = Guid.NewGuid();
        typeof(Portfolio).GetProperty("Id")!.SetValue(portfolioA, idA);
        typeof(Portfolio).GetProperty("Id")!.SetValue(portfolioB, idB);
        portfolioA.Holdings.Add(Holding.Create(idA, orgA, "BTC-USD", 0.5m, 40000m)); // A: 0.5
        portfolioB.Holdings.Add(Holding.Create(idB, orgB, "BTC-USD", 2.0m, 30000m)); // B: 2.0 (different)

        var repo = Substitute.For<IPortfolioRepository>();
        repo.FindAsync(idA, orgA, Arg.Any<CancellationToken>()).Returns(portfolioA);
        repo.FindAsync(idA, Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(call => (Guid)call[1] == orgA ? portfolioA : null);
        repo.FindAsync(idB, orgB, Arg.Any<CancellationToken>()).Returns(portfolioB);
        repo.FindAsync(idB, Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(call => (Guid)call[1] == orgB ? portfolioB : null);
        repo.ListByHoldingTickerAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(new List<Portfolio> { portfolioA, portfolioB });

        using var factory = CreateFactory(repo);
        var tokens = factory.Services.GetRequiredService<ITokenService>();
        var tokenA = tokens.CreateAccessToken(new AccessTokenRequest(userA, orgA, "a@example.com", "stamp", [RoleNames.OrganizationOwner], PermissionConstants.All, Guid.NewGuid(), DateTimeOffset.UtcNow)).Value;
        var tokenB = tokens.CreateAccessToken(new AccessTokenRequest(userB, orgB, "b@example.com", "stamp", [RoleNames.OrganizationOwner], PermissionConstants.All, Guid.NewGuid(), DateTimeOffset.UtcNow)).Value;
        var tracker = factory.Services.GetRequiredService<PortfolioValuationTracker>();

        var receivedA = new List<JsonElement>();
        var receivedB = new List<JsonElement>();
        var tcsA = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var tcsB = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        await using var connA = new HubConnectionBuilder()
            .WithUrl(new Uri(factory.Server.BaseAddress, "/hubs/portfolio"), o => { o.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler(); o.AccessTokenProvider = () => Task.FromResult<string?>(tokenA); })
            .Build();
        await using var connB = new HubConnectionBuilder()
            .WithUrl(new Uri(factory.Server.BaseAddress, "/hubs/portfolio"), o => { o.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler(); o.AccessTokenProvider = () => Task.FromResult<string?>(tokenB); })
            .Build();

        connA.On<JsonElement>("portfolioValue", p => { lock (receivedA) { receivedA.Add(p.Clone()); } tcsA.TrySetResult(true); });
        connB.On<JsonElement>("portfolioValue", p => { lock (receivedB) { receivedB.Add(p.Clone()); } tcsB.TrySetResult(true); });

        await connA.StartAsync();
        await connB.StartAsync();
        await connA.InvokeAsync<object>("SubscribePortfolio", idA);
        await connB.InvokeAsync<object>("SubscribePortfolio", idB);

        await tracker.OnMarketPriceAsync("BTC-USD", 50000m, DateTimeOffset.UtcNow, "binance", delayed: false, quoteAsset: "USDT");
        await Task.WhenAll(tcsA.Task.WaitAsync(TimeSpan.FromSeconds(5)), tcsB.Task.WaitAsync(TimeSpan.FromSeconds(5)));

        // allow any stray messages
        await Task.Delay(300);

        lock (receivedA)
        {
            receivedA.Should().NotBeEmpty();
            receivedA.Should().OnlyContain(p => p.GetProperty("portfolioId").GetGuid() == idA);
            var last = receivedA.Last();
            last.GetProperty("marketValue").GetDecimal().Should().Be(25000m); // 0.5 * 50000
            last.GetProperty("holdings").GetArrayLength().Should().Be(1);
            last.GetProperty("holdings")[0].GetProperty("quantity").GetDecimal().Should().Be(0.5m);
        }
        lock (receivedB)
        {
            receivedB.Should().NotBeEmpty();
            receivedB.Should().OnlyContain(p => p.GetProperty("portfolioId").GetGuid() == idB);
            var last = receivedB.Last();
            last.GetProperty("marketValue").GetDecimal().Should().Be(100000m); // 2.0 * 50000
            last.GetProperty("holdings").GetArrayLength().Should().Be(1);
            last.GetProperty("holdings")[0].GetProperty("quantity").GetDecimal().Should().Be(2.0m);
        }
    }

    [Fact]
    public async Task Other_tenant_portfolio_subscribe_is_rejected()
    {
        var portfolioId = Guid.NewGuid();
        var portfolio = Portfolio.Create(OtherOrgId, "Other", null, "USD", null, DateTimeOffset.UtcNow);
        typeof(Portfolio).GetProperty("Id")!.SetValue(portfolio, portfolioId);

        var repo = Substitute.For<IPortfolioRepository>();
        repo.FindAsync(portfolioId, OtherOrgId, Arg.Any<CancellationToken>()).Returns(portfolio);
        repo.FindAsync(portfolioId, OrgId, Arg.Any<CancellationToken>()).Returns((Portfolio?)null);

        using var factory = CreateFactory(repo);
        var token = MakeToken(factory);

        await using var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(factory.Server.BaseAddress, "/hubs/portfolio"), o =>
            {
                o.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                o.AccessTokenProvider = () => Task.FromResult<string?>(token);
            })
            .Build();

        await connection.StartAsync();
        Func<Task> act = () => connection.InvokeAsync<object>("SubscribePortfolio", portfolioId);
        var ex = await act.Should().ThrowAsync<Exception>();
        ex.Which.GetType().Name.Should().Be("HubException");
    }
}
