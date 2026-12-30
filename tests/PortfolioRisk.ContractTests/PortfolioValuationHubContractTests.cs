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
