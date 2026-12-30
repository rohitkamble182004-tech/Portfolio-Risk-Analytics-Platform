using System.Security.Claims;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using PortfolioRisk.Api.Clients;
using PortfolioRisk.Api.Hubs;
using PortfolioRisk.Application.Abstractions;
using Xunit;

namespace PortfolioRisk.Infrastructure.Tests;

public sealed class MarketHubTests
{
    private static readonly Guid UserId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid OrgId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private sealed class TestHubCallerContext(string connectionId, ClaimsPrincipal user) : HubCallerContext
    {
        private readonly Dictionary<object, object?> _items = new();
        public override string ConnectionId => connectionId;
        public override ClaimsPrincipal User => user;
        public override string? UserIdentifier => user.FindFirst("sub")?.Value;
        public override IDictionary<object, object?> Items => _items;
        public override Microsoft.AspNetCore.Http.Features.IFeatureCollection Features =>
            new Microsoft.AspNetCore.Http.Features.FeatureCollection();
        public override CancellationToken ConnectionAborted => CancellationToken.None;
        public override void Abort() { }
    }

    private static ClaimsPrincipal Principal(bool authenticated)
    {
        var claims = authenticated
            ? new[]
            {
                new Claim("sub", UserId.ToString()),
                new Claim("organization_id", OrgId.ToString()),
            }
            : Array.Empty<Claim>();
        return new ClaimsPrincipal(new ClaimsIdentity(claims, authenticated ? "Bearer" : null));
    }

    private static (MarketHub Hub, ILiveMarketSubscriptionClient Subscriptions, IGroupManager Groups, TestHubCallerContext Context) CreateHub(
        bool authenticated = true, int maxConnectionsPerUser = 4)
    {
        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.IsAuthenticated.Returns(authenticated);
        currentUser.UserId.Returns(authenticated ? UserId : null);
        currentUser.OrganizationId.Returns(authenticated ? OrgId : null);
        currentUser.Principal.Returns(Principal(authenticated));

        var subscriptions = Substitute.For<ILiveMarketSubscriptionClient>();
        subscriptions.SubscribeAsync(Arg.Any<string>(), OrgId, Arg.Any<CancellationToken>()).Returns(true);
        subscriptions.UnsubscribeAsync(Arg.Any<string>(), OrgId, Arg.Any<CancellationToken>()).Returns(true);

        var groups = Substitute.For<IGroupManager>();
        var clients = Substitute.For<IHubCallerClients>();
        clients.Caller.Returns(Substitute.For<ISingleClientProxy>());

        var context = new TestHubCallerContext("conn-1", Principal(authenticated));
        var limiter = new MarketHubConnectionLimiter(maxConnectionsPerUser);
        var hub = new MarketHub(currentUser, subscriptions, limiter, NullLogger<MarketHub>.Instance)
        {
            Context = context,
            Groups = groups,
            Clients = clients,
        };
        return (hub, subscriptions, groups, context);
    }

    [Fact]
    public async Task Subscribe_joins_symbol_interval_group_and_calls_refcounted_python_endpoint()
    {
        var (hub, subscriptions, groups, _) = CreateHub();
        await hub.OnConnectedAsync();

        var result = await hub.Subscribe("aapl", "1m");

        await groups.Received(1).AddToGroupAsync("conn-1", "AAPL:1m", Arg.Any<CancellationToken>());
        await subscriptions.Received(1).SubscribeAsync("AAPL", OrgId, Arg.Any<CancellationToken>());
        result.Should().BeEquivalentTo(new { group = "AAPL:1m", symbol = "AAPL", interval = "1m", subscribed = true, delayed = true });
    }

    [Fact]
    public async Task Unsubscribe_leaves_group_and_releases_upstream_refcount()
    {
        var (hub, subscriptions, groups, _) = CreateHub();
        await hub.OnConnectedAsync();
        await hub.Subscribe("AAPL", "5m");

        await hub.Unsubscribe("AAPL", "5m");

        await groups.Received(1).RemoveFromGroupAsync("conn-1", "AAPL:5m", Arg.Any<CancellationToken>());
        await subscriptions.Received(1).UnsubscribeAsync("AAPL", OrgId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Multiple_intervals_of_same_symbol_only_release_upstream_on_last_unsubscribe()
    {
        var (hub, subscriptions, groups, _) = CreateHub();
        await hub.OnConnectedAsync();
        await hub.Subscribe("AAPL", "1m");
        await hub.Subscribe("AAPL", "5m");
        await subscriptions.Received(1).SubscribeAsync("AAPL", OrgId, Arg.Any<CancellationToken>());

        await hub.Unsubscribe("AAPL", "1m");

        await groups.Received(1).RemoveFromGroupAsync("conn-1", "AAPL:1m", Arg.Any<CancellationToken>());
        await subscriptions.DidNotReceive().UnsubscribeAsync("AAPL", OrgId, Arg.Any<CancellationToken>());

        await hub.Unsubscribe("AAPL", "5m");

        await subscriptions.Received(1).UnsubscribeAsync("AAPL", OrgId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Two_connections_holding_same_symbol_each_release_one_upstream_refcount()
    {
        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.IsAuthenticated.Returns(true);
        currentUser.UserId.Returns(UserId);
        currentUser.OrganizationId.Returns(OrgId);
        currentUser.Principal.Returns(Principal(true));
        var subscriptions = Substitute.For<ILiveMarketSubscriptionClient>();
        subscriptions.SubscribeAsync(Arg.Any<string>(), OrgId, Arg.Any<CancellationToken>()).Returns(true);
        subscriptions.UnsubscribeAsync(Arg.Any<string>(), OrgId, Arg.Any<CancellationToken>()).Returns(true);
        var limiter = new MarketHubConnectionLimiter(4);
        var hub1 = new MarketHub(currentUser, subscriptions, limiter, NullLogger<MarketHub>.Instance)
        {
            Context = new TestHubCallerContext("conn-1", Principal(true)),
            Groups = Substitute.For<IGroupManager>(),
            Clients = Substitute.For<IHubCallerClients>(),
        };
        var hub2 = new MarketHub(currentUser, subscriptions, limiter, NullLogger<MarketHub>.Instance)
        {
            Context = new TestHubCallerContext("conn-2", Principal(true)),
            Groups = Substitute.For<IGroupManager>(),
            Clients = Substitute.For<IHubCallerClients>(),
        };

        await hub1.OnConnectedAsync();
        await hub2.OnConnectedAsync();
        await hub1.Subscribe("AAPL", "1m");
        await hub2.Subscribe("AAPL", "1m");
        await subscriptions.Received(2).SubscribeAsync("AAPL", OrgId, Arg.Any<CancellationToken>());

        var limiterCheck = new MarketHubConnectionLimiter(4);
        limiterCheck.TryAddConnection(UserId, "conn-1").Should().BeTrue();
        limiterCheck.TryAddWatch("conn-1", "AAPL", "1m").Should().BeTrue();
        limiterCheck.RemoveConnection("conn-1").Should().BeEquivalentTo(["AAPL"]);

        limiter.ConnectionCount(UserId).Should().Be(2);
        await hub1.OnDisconnectedAsync(null);
        await subscriptions.Received(1).UnsubscribeAsync("AAPL", OrgId, Arg.Any<CancellationToken>());

        await hub2.OnDisconnectedAsync(null);
        await subscriptions.Received(2).UnsubscribeAsync("AAPL", OrgId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Upstream_failure_does_not_leak_a_local_watch()
    {
        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.IsAuthenticated.Returns(true);
        currentUser.UserId.Returns(UserId);
        currentUser.OrganizationId.Returns(OrgId);
        currentUser.Principal.Returns(Principal(true));
        var subscriptions = Substitute.For<ILiveMarketSubscriptionClient>();
        subscriptions.SubscribeAsync(Arg.Any<string>(), OrgId, Arg.Any<CancellationToken>()).Returns(false);
        var hub = new MarketHub(currentUser, subscriptions, new MarketHubConnectionLimiter(4), NullLogger<MarketHub>.Instance)
        {
            Context = new TestHubCallerContext("conn-1", Principal(true)),
            Groups = Substitute.For<IGroupManager>(),
            Clients = Substitute.For<IHubCallerClients>(),
        };

        await hub.OnConnectedAsync();
        var result = await hub.Subscribe("AAPL", "1m");
        await hub.OnDisconnectedAsync(null);

        result.Should().BeEquivalentTo(new { group = "AAPL:1m", symbol = "AAPL", interval = "1m", subscribed = false, delayed = true });
        await subscriptions.DidNotReceive().UnsubscribeAsync(Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Unauthenticated_connection_is_rejected()
    {
        var (hub, subscriptions, _, _) = CreateHub(authenticated: false);
        var act = async () => await hub.OnConnectedAsync();
        await act.Should().ThrowAsync<HubException>().WithMessage("unauthorized");
        await subscriptions.DidNotReceive().SubscribeAsync(Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Connection_limit_per_user_is_enforced()
    {
        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.IsAuthenticated.Returns(true);
        currentUser.UserId.Returns(UserId);
        currentUser.OrganizationId.Returns(OrgId);
        currentUser.Principal.Returns(Principal(true));
        var limiter = new MarketHubConnectionLimiter(1);
        var hub1 = new MarketHub(currentUser, Substitute.For<ILiveMarketSubscriptionClient>(), limiter, NullLogger<MarketHub>.Instance)
        {
            Context = new TestHubCallerContext("conn-1", Principal(true)),
            Groups = Substitute.For<IGroupManager>(),
            Clients = Substitute.For<IHubCallerClients>(),
        };
        var hub2 = new MarketHub(currentUser, Substitute.For<ILiveMarketSubscriptionClient>(), limiter, NullLogger<MarketHub>.Instance)
        {
            Context = new TestHubCallerContext("conn-2", Principal(true)),
            Groups = Substitute.For<IGroupManager>(),
            Clients = Substitute.For<IHubCallerClients>(),
        };

        await hub1.OnConnectedAsync();
        var act = async () => await hub2.OnConnectedAsync();
        await act.Should().ThrowAsync<HubException>().WithMessage("connection_limit_exceeded");
    }

    [Fact]
    public async Task Disconnect_releases_active_symbol_refcounts()
    {
        var (hub, subscriptions, _, _) = CreateHub();
        await hub.OnConnectedAsync();
        await hub.Subscribe("AAPL", "1m");
        await hub.Subscribe("MSFT", "5m");

        await hub.OnDisconnectedAsync(null);

        await subscriptions.Received(1).UnsubscribeAsync("AAPL", OrgId, Arg.Any<CancellationToken>());
        await subscriptions.Received(1).UnsubscribeAsync("MSFT", OrgId, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("market:candle:live:AAPL:1m", "candleUpdate", "AAPL", "1m")]
    [InlineData("market:candle:AAPL:5m", "candleClose", "AAPL", "5m")]
    [InlineData("market:tick:MSFT", "tick", "MSFT", null)]
    public void Channel_parser_maps_pubsub_channels_to_group_events(string channel, string expectedMethod, string symbol, string? interval)
    {
        MarketChannelParser.TryParse(channel, out var kind, out var parsedSymbol, out var parsedInterval).Should().BeTrue();
        parsedSymbol.Should().Be(symbol);
        parsedInterval.Should().Be(interval);
        (kind switch
        {
            MarketEventKind.CandleUpdate => "candleUpdate",
            MarketEventKind.CandleClose => "candleClose",
            _ => "tick",
        }).Should().Be(expectedMethod);
    }

    [Fact]
    public async Task Event_sink_forwards_payload_verbatim_to_symbol_interval_group()
    {
        var hubContext = Substitute.For<IHubContext<MarketHub>>();
        var clients = Substitute.For<IHubClients>();
        var groupProxy = Substitute.For<IClientProxy>();
        hubContext.Clients.Returns(clients);
        clients.Group("AAPL:1m").Returns(groupProxy);
        var sink = new MarketHubEventSink(hubContext);

        using var doc = JsonDocument.Parse("{\"type\":\"candle_close\",\"candle\":{\"source\":\"finnhub\",\"delayedFlag\":true,\"isClosed\":true}}");
        await sink.SendAsync(MarketEventKind.CandleClose, "AAPL", "1m", doc.RootElement.Clone());

        var calls = groupProxy.ReceivedCalls().ToArray();
        calls.Should().HaveCount(1);
        calls[0].GetMethodInfo().Name.Should().Be("SendCoreAsync");
        var args = calls[0].GetArguments();
        args[0].Should().Be("candleClose");
        var forwarded = (JsonElement)((object[])args[1]!)[0];
        forwarded.GetProperty("candle").GetProperty("delayedFlag").GetBoolean().Should().BeTrue();
        forwarded.GetProperty("candle").GetProperty("source").GetString().Should().Be("finnhub");
    }
}
