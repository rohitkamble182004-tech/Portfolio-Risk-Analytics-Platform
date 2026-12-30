using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using PortfolioRisk.Api.Valuation;
using PortfolioRisk.Application.PortfolioValuation;
using PortfolioRisk.Application.PortfolioManagement;
using PortfolioRisk.Domain;
using Xunit;

namespace PortfolioRisk.Infrastructure.Tests;

public sealed class PortfolioValuationTrackerTests
{
    private static readonly Guid OrgA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid OrgB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    [Fact]
    public async Task Debounce_coalesces_burst_of_ticks_into_one_valuation_broadcast_per_portfolio()
    {
        var (tracker, publisher, repo) = CreateTracker(debounceMs: 150);
        var portfolio = MakePortfolio(OrgA, "AAPL", 10m, 100m);
        repo.FindAsync(portfolio.Id, OrgA, Arg.Any<CancellationToken>()).Returns(portfolio);

        tracker.SchedulePortfolio(portfolio);
        tracker.SchedulePortfolio(portfolio);
        tracker.SchedulePortfolio(portfolio);
        await Task.Delay(350);

        await publisher.Received(1).PublishValuationAsync(
            Arg.Is<PortfolioValuationSnapshot>(v => v.PortfolioId == portfolio.Id),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Tick_updates_valuation_without_recomputing_risk()
    {
        var (tracker, publisher, repo) = CreateTracker(debounceMs: 80);
        var portfolio = MakePortfolio(OrgA, "AAPL", 2m, 50m);
        repo.ListByHoldingTickerAsync("AAPL", Arg.Any<CancellationToken>()).Returns(new List<Portfolio> { portfolio });
        repo.FindAsync(portfolio.Id, OrgA, Arg.Any<CancellationToken>()).Returns(portfolio);
        tracker.RecordRiskComputed(portfolio.Id, DateTimeOffset.UtcNow.AddMinutes(-10), "market_data_service");

        await tracker.OnMarketPriceAsync("AAPL", 120m, DateTimeOffset.UtcNow, "finnhub", delayed: true);
        await Task.Delay(250);

        await publisher.Received().PublishValuationAsync(Arg.Any<PortfolioValuationSnapshot>(), Arg.Any<CancellationToken>());
        await publisher.DidNotReceive().PublishRiskFreshnessAsync(Arg.Any<Guid>(), Arg.Any<PortfolioRiskFreshnessSnapshot>(), Arg.Any<CancellationToken>());
        tracker.GetRiskFreshness(portfolio.Id).RiskAsOfUtc.Should().NotBeNull();
    }

    [Fact]
    public async Task Delayed_price_marks_valuation_as_delayed_and_risk_has_asof_staleness()
    {
        var (tracker, _, repo) = CreateTracker(debounceMs: 60);
        var portfolio = MakePortfolio(OrgA, "MSFT", 5m, 200m);
        repo.ListByHoldingTickerAsync("MSFT", Arg.Any<CancellationToken>()).Returns(new List<Portfolio> { portfolio });
        repo.FindAsync(portfolio.Id, OrgA, Arg.Any<CancellationToken>()).Returns(portfolio);
        tracker.RecordRiskComputed(portfolio.Id, DateTimeOffset.UtcNow.AddMinutes(-5), "market_data_service");

        await tracker.OnMarketPriceAsync("MSFT", 300m, DateTimeOffset.UtcNow, "finnhub", delayed: true);
        await Task.Delay(200);

        var valuation = tracker.TryGetValuation(portfolio.Id);
        valuation.Should().NotBeNull();
        valuation!.Delayed.Should().BeTrue();
        valuation.Freshness.Should().Be("delayed");
        valuation.MarketValue.Should().Be(1500m);

        var risk = tracker.GetRiskFreshness(portfolio.Id);
        risk.RiskAsOfUtc.Should().NotBeNull();
        risk.IsStale.Should().BeTrue(); // valuation newer than risk
    }

    [Fact]
    public void No_price_means_unknown_freshness_and_null_market_value()
    {
        var (tracker, _, _) = CreateTracker(debounceMs: 60);
        var portfolio = MakePortfolio(OrgA, "AAPL", 10m, 100m);

        var valuation = tracker.Compute(portfolio);

        valuation.Freshness.Should().Be("unknown");
        valuation.MarketValue.Should().BeNull();
        valuation.UnrealizedPnl.Should().BeNull();
        valuation.ReturnPct.Should().BeNull();
        valuation.ValuationAsOfUtc.Should().BeNull();
        valuation.PriceSource.Should().BeNull();
        valuation.Delayed.Should().BeFalse();
        valuation.CostBasis.Should().Be(1000m);
    }

    [Fact]
    public async Task Tenant_isolation_publish_targets_only_the_affected_portfolio_group()
    {
        var (tracker, publisher, repo) = CreateTracker(debounceMs: 60);
        var portfolioA = MakePortfolio(OrgA, "AAPL", 1m, 100m);
        var portfolioB = MakePortfolio(OrgB, "AAPL", 1m, 100m);
        repo.ListByHoldingTickerAsync("AAPL", Arg.Any<CancellationToken>()).Returns(new List<Portfolio> { portfolioA, portfolioB });
        repo.FindAsync(portfolioA.Id, OrgA, Arg.Any<CancellationToken>()).Returns(portfolioA);
        repo.FindAsync(portfolioB.Id, OrgB, Arg.Any<CancellationToken>()).Returns(portfolioB);

        await tracker.OnMarketPriceAsync("AAPL", 150m, DateTimeOffset.UtcNow, "finnhub", delayed: true);
        await Task.Delay(250);

        // Publisher is called once per affected portfolio, but each snapshot carries that portfolio's own id/org.
        // SignalR group routing (portfolio:{id}) and hub auth enforce tenant isolation at delivery time.
        var calls = publisher.ReceivedCalls().Where(c => c.GetMethodInfo().Name == nameof(IPortfolioValuationPublisher.PublishValuationAsync)).ToList();
        calls.Should().HaveCount(2);
        var snapshots = calls.Select(c => (PortfolioValuationSnapshot)c.GetArguments()[0]!).ToList();
        snapshots.Select(s => s.PortfolioId).Should().BeEquivalentTo(new[] { portfolioA.Id, portfolioB.Id });
        snapshots.Single(s => s.PortfolioId == portfolioA.Id).OrganizationId.Should().Be(OrgA);
        snapshots.Single(s => s.PortfolioId == portfolioB.Id).OrganizationId.Should().Be(OrgB);
        snapshots.Should().OnlyContain(s => s.Delayed);
    }

    [Fact]
    public async Task Risk_cadence_tracker_does_not_recompute_risk_per_tick()
    {
        // Timer service (not this tracker) is responsible for scheduled recalculation.
        var (tracker, publisher, repo) = CreateTracker(debounceMs: 50);
        var portfolio = MakePortfolio(OrgA, "AAPL", 1m, 100m);
        repo.ListByHoldingTickerAsync("AAPL", Arg.Any<CancellationToken>()).Returns(new List<Portfolio> { portfolio });
        repo.FindAsync(portfolio.Id, OrgA, Arg.Any<CancellationToken>()).Returns(portfolio);

        for (var i = 0; i < 5; i++)
            await tracker.OnMarketPriceAsync("AAPL", 100m + i, DateTimeOffset.UtcNow, "finnhub", delayed: true);
        await Task.Delay(250);

        await publisher.DidNotReceive().PublishRiskFreshnessAsync(Arg.Any<Guid>(), Arg.Any<PortfolioRiskFreshnessSnapshot>(), Arg.Any<CancellationToken>());
        tracker.DirtyPortfolioIds().Should().Contain(portfolio.Id);
    }

    [Fact]
    public async Task Risk_recalculates_on_timer_tick_not_per_price_tick()
    {
        var (tracker, publisher, repo) = CreateTracker(debounceMs: 40);
        var portfolio = MakePortfolio(OrgA, "AAPL", 1m, 100m);
        repo.ListByHoldingTickerAsync("AAPL", Arg.Any<CancellationToken>()).Returns(new List<Portfolio> { portfolio });
        repo.FindAsync(portfolio.Id, OrgA, Arg.Any<CancellationToken>()).Returns(portfolio);

        var recalculator = Substitute.For<IPortfolioRiskRecalculator>();
        recalculator.RecalculateAsync(portfolio.Id, OrgA, Arg.Any<CancellationToken>())
            .Returns(new PortfolioRiskFreshnessSnapshot(portfolio.Id, DateTimeOffset.UtcNow, false, "market_data_service", "computed"));

        var scopeFactory = Substitute.For<IServiceScopeFactory>();
        var scope = Substitute.For<IServiceScope>();
        var sp = Substitute.For<IServiceProvider>();
        scopeFactory.CreateScope().Returns(scope);
        scope.ServiceProvider.Returns(sp);
        sp.GetService(typeof(IPortfolioRiskRecalculator)).Returns(recalculator);
        sp.GetService(typeof(IPortfolioValuationPublisher)).Returns(publisher);

        var svc = new PortfolioRiskRecalculationService(scopeFactory, tracker, Options.Create(new PortfolioValuationOptions { RiskRecalcIntervalSeconds = 60, Enabled = true }), NullLogger<PortfolioRiskRecalculationService>.Instance);

        // 5 price ticks -> no risk recalc
        for (var i = 0; i < 5; i++)
            await tracker.OnMarketPriceAsync("AAPL", 100m + i, DateTimeOffset.UtcNow, "finnhub", delayed: true);
        await Task.Delay(150);
        await recalculator.DidNotReceive().RecalculateAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());

        // one timer pass -> one recalc
        await svc.RunOnceAsync(CancellationToken.None);
        await recalculator.Received(1).RecalculateAsync(portfolio.Id, OrgA, Arg.Any<CancellationToken>());
        await publisher.Received(1).PublishRiskFreshnessAsync(portfolio.Id, Arg.Any<PortfolioRiskFreshnessSnapshot>(), Arg.Any<CancellationToken>());
    }

    private static (PortfolioValuationTracker Tracker, IPortfolioValuationPublisher Publisher, IPortfolioRepository Repo) CreateTracker(int debounceMs)
    {
        var repo = Substitute.For<IPortfolioRepository>();
        var publisher = Substitute.For<IPortfolioValuationPublisher>();
        var scopeFactory = Substitute.For<IServiceScopeFactory>();
        var scope = Substitute.For<IServiceScope>();
        var sp = Substitute.For<IServiceProvider>();
        var tenantContext = Substitute.For<PortfolioRisk.Application.Abstractions.ITenantContext>();
        tenantContext.BeginSystemContext(Arg.Any<string>(), Arg.Any<Guid?>()).Returns(Substitute.For<IDisposable>());
        scopeFactory.CreateScope().Returns(scope);
        scope.ServiceProvider.Returns(sp);
        sp.GetService(typeof(IPortfolioRepository)).Returns(repo);
        sp.GetService(typeof(PortfolioRisk.Application.Abstractions.ITenantContext)).Returns(tenantContext);

        var options = Options.Create(new PortfolioValuationOptions { DebounceMilliseconds = debounceMs, Enabled = true, RiskRecalcIntervalSeconds = 60 });
        var tracker = new PortfolioValuationTracker(scopeFactory, publisher, options, NullLogger<PortfolioValuationTracker>.Instance);
        return (tracker, publisher, repo);
    }

    [Fact]
    public void Binance_canonical_tick_yields_live_valuation_with_usdt_quote_asset()
    {
        var (tracker, _, _) = CreateTracker(debounceMs: 60);
        var portfolio = Portfolio.Create(OrgA, "Crypto", null, "USD", null, DateTimeOffset.UtcNow);
        portfolio.Holdings.Add(Holding.Create(portfolio.Id, OrgA, "BTC-USD", 0.5m, 40000m));

        // Simulate relayed Binance tick/candle price (canonical symbol, delayed_flag=false, quoteAsset USDT)
        tracker.Upsert(new LivePriceSnapshot("BTC-USD", 50000m, DateTimeOffset.UtcNow, "binance", Delayed: false, QuoteAsset: "USDT"));

        var valuation = tracker.Compute(portfolio);

        valuation.Freshness.Should().Be("live");
        valuation.Delayed.Should().BeFalse();
        valuation.PriceSource.Should().Be("binance");
        valuation.QuoteAsset.Should().Be("USDT");
        valuation.MarketValue.Should().Be(25000m); // 0.5 * 50000
        valuation.UnrealizedPnl.Should().Be(5000m); // 25000 - (0.5*40000)
        valuation.Holdings.Single().QuoteAsset.Should().Be("USDT");
    }

    [Fact]
    public void Mixed_portfolio_delayed_equity_and_live_crypto_is_conservatively_delayed()
    {
        var (tracker, _, _) = CreateTracker(debounceMs: 60);
        var portfolio = Portfolio.Create(OrgA, "Mixed", null, "USD", null, DateTimeOffset.UtcNow);
        portfolio.Holdings.Add(Holding.Create(portfolio.Id, OrgA, "AAPL", 10m, 100m));
        portfolio.Holdings.Add(Holding.Create(portfolio.Id, OrgA, "BTC-USD", 0.1m, 40000m));

        tracker.Upsert(new LivePriceSnapshot("AAPL", 150m, DateTimeOffset.UtcNow, "finnhub", Delayed: true, QuoteAsset: "USD"));
        tracker.Upsert(new LivePriceSnapshot("BTC-USD", 50000m, DateTimeOffset.UtcNow, "binance", Delayed: false, QuoteAsset: "USDT"));

        var valuation = tracker.Compute(portfolio);

        valuation.Freshness.Should().Be("delayed");
        valuation.Delayed.Should().BeTrue(); // most conservative label
        valuation.Freshness.Should().NotBe("live");
        valuation.MarketValue.Should().Be(10m * 150m + 0.1m * 50000m);
        // mixed quote assets => no single quoteAsset surfaced
        valuation.QuoteAsset.Should().BeNull();
    }

    [Fact]
    public void Candle_with_no_update_time_fields_is_not_treated_as_live_priced_update()
    {
        var json = System.Text.Json.JsonDocument.Parse("""
            {"type":"candle_update","channel":"market:candle:live:BTC-USD:1m","candle":{"symbol":"BTC-USD","interval":"1m","t":"2026-12-30T11:07:00Z","o":48771.02,"h":48771.02,"l":48771.02,"c":48771.02,"v":0.00026,"tradeCount":1,"source":"binance","delayedFlag":false,"isClosed":false}}
            """);
        var ok = PortfolioRisk.Api.Hubs.MarketHubEventSink.TryExtractPrice(PortfolioRisk.Api.Hubs.MarketEventKind.CandleUpdate, json.RootElement, out var price, out var asOf, out var source, out var delayed, out var quoteAsset);
        // No trustworthy update time => must not produce a "live" priced update.
        ok.Should().BeFalse();
    }

    [Fact]
    public async Task Stale_live_snapshot_is_republished_as_stale_when_no_ticks_arrive()
    {
        var (tracker, publisher, _) = CreateTracker(debounceMs: 60);
        var portfolio = MakePortfolio(OrgA, "BTC-USD", 0.5m, 40000m);
        var oldTick = DateTimeOffset.UtcNow.AddSeconds(-120);
        tracker.Upsert(new LivePriceSnapshot("BTC-USD", 50000m, oldTick, "binance", Delayed: false, QuoteAsset: "USDT"));
        // seed snapshot as live (simulating previous publish)
        var live = tracker.Compute(portfolio, oldTick.AddSeconds(5));
        live.Freshness.Should().Be("live");
        var valuationsField = typeof(PortfolioValuationTracker).GetField("_valuations", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var dict = (System.Collections.Concurrent.ConcurrentDictionary<Guid, PortfolioValuationSnapshot>)valuationsField!.GetValue(tracker)!;
        dict[portfolio.Id] = live;

        await tracker.RepublishStaleValuationsAsync();

        await publisher.Received(1).PublishValuationAsync(
            Arg.Is<PortfolioValuationSnapshot>(v => v.PortfolioId == portfolio.Id && v.Freshness == "stale" && v.MarketValue == 25000m),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Out_of_order_older_price_does_not_move_asof_backwards()
    {
        var (tracker, _, _) = CreateTracker(debounceMs: 60);
        var portfolio = MakePortfolio(OrgA, "BTC-USD", 1m, 100m);

        var newer = DateTimeOffset.Parse("2026-12-30T11:07:42Z");
        var older = DateTimeOffset.Parse("2026-12-30T11:06:00Z");
        tracker.Upsert(new LivePriceSnapshot("BTC-USD", 50000m, newer, "binance", Delayed: false, QuoteAsset: "USDT"));
        // out-of-order older update arrives later -> must be ignored
        tracker.Upsert(new LivePriceSnapshot("BTC-USD", 49000m, older, "binance", Delayed: false, QuoteAsset: "USDT"));

        var snap = tracker.Compute(portfolio, newer.AddSeconds(5));
        snap.ValuationAsOfUtc.Should().Be(newer);
        snap.MarketValue.Should().Be(50000m);
        snap.Freshness.Should().Be("live");
    }

    [Fact]
    public async Task RepublishStaleValuationsAsync_skips_when_no_snapshot_or_not_live()
    {
        var (tracker, publisher, _) = CreateTracker(debounceMs: 60);
        await tracker.RepublishStaleValuationsAsync();
        await publisher.DidNotReceive().PublishValuationAsync(Arg.Any<PortfolioValuationSnapshot>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Timer_driven_risk_recalc_and_stale_republish_work_without_http_context()
    {
        var repo = Substitute.For<IPortfolioRepository>();
        var publisher = Substitute.For<IPortfolioValuationPublisher>();
        var recalculator = Substitute.For<IPortfolioRiskRecalculator>();
        var scopeFactory = Substitute.For<IServiceScopeFactory>();
        var scope = Substitute.For<IServiceScope>();
        var sp = Substitute.For<IServiceProvider>();
        var tenantContext = Substitute.For<PortfolioRisk.Application.Abstractions.ITenantContext>();
        tenantContext.BeginSystemContext(Arg.Any<string>(), Arg.Any<Guid?>()).Returns(Substitute.For<IDisposable>());
        scopeFactory.CreateScope().Returns(scope);
        scope.ServiceProvider.Returns(sp);
        sp.GetService(typeof(IPortfolioRepository)).Returns(repo);
        sp.GetService(typeof(PortfolioRisk.Application.Abstractions.ITenantContext)).Returns(tenantContext);
        sp.GetService(typeof(IPortfolioRiskRecalculator)).Returns(recalculator);
        sp.GetService(typeof(IPortfolioValuationPublisher)).Returns(publisher);

        var options = Options.Create(new PortfolioValuationOptions { DebounceMilliseconds = 60, Enabled = true, RiskRecalcIntervalSeconds = 60, LiveStaleAfterSeconds = 60 });
        var tracker = new PortfolioValuationTracker(scopeFactory, publisher, options, NullLogger<PortfolioValuationTracker>.Instance);
        var portfolio = MakePortfolio(OrgA, "BTC-USD", 0.5m, 40000m);

        // stale republish path (no DB, no HTTP context)
        var oldTick = DateTimeOffset.UtcNow.AddSeconds(-120);
        tracker.Upsert(new LivePriceSnapshot("BTC-USD", 50000m, oldTick, "binance", Delayed: false, QuoteAsset: "USDT"));
        var live = tracker.Compute(portfolio, oldTick.AddSeconds(5));
        var valuationsField = typeof(PortfolioValuationTracker).GetField("_valuations", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var dict = (System.Collections.Concurrent.ConcurrentDictionary<Guid, PortfolioValuationSnapshot>)valuationsField!.GetValue(tracker)!;
        dict[portfolio.Id] = live;
        // mark dirty + org mapping without scheduling debounce (no HTTP context / no background noise)
        var dirtyField = typeof(PortfolioValuationTracker).GetField("_dirty", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        ((System.Collections.Concurrent.ConcurrentDictionary<Guid, byte>)dirtyField!.GetValue(tracker)!)[portfolio.Id] = 0;
        var orgField = typeof(PortfolioValuationTracker).GetField("_portfolioOrganizations", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        ((System.Collections.Concurrent.ConcurrentDictionary<Guid, Guid>)orgField!.GetValue(tracker)!)[portfolio.Id] = OrgA;
        await tracker.RepublishStaleValuationsAsync();
        await publisher.Received().PublishValuationAsync(Arg.Is<PortfolioValuationSnapshot>(v => v.PortfolioId == portfolio.Id && v.Freshness == "stale"), Arg.Any<CancellationToken>());

        // timer-driven risk recalc path (background scope, no HTTP context)
        var riskSnap = new PortfolioRiskFreshnessSnapshot(portfolio.Id, DateTimeOffset.UtcNow, false, "market_data_service", "computed");
        recalculator.RecalculateAsync(portfolio.Id, OrgA, Arg.Any<CancellationToken>()).Returns(riskSnap);
        var svc = new PortfolioRiskRecalculationService(scopeFactory, tracker, options, NullLogger<PortfolioRiskRecalculationService>.Instance);
        await svc.RunOnceAsync(CancellationToken.None);

        await recalculator.Received(1).RecalculateAsync(portfolio.Id, OrgA, Arg.Any<CancellationToken>());
        await publisher.Received().PublishRiskFreshnessAsync(portfolio.Id, Arg.Is<PortfolioRiskFreshnessSnapshot>(r => !r.IsStale), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void MarketEventSink_extracts_quote_asset_from_binance_candle_payload()
    {
        var json = System.Text.Json.JsonDocument.Parse("""
            {"type":"candle_update","channel":"market:candle:live:BTC-USD:1m","candle":{"symbol":"BTC-USD","interval":"1m","t":"2026-12-30T11:07:00Z","o":48771.02,"h":48771.02,"l":48771.02,"c":48771.02,"v":0.00026,"tradeCount":1,"source":"binance","delayedFlag":false,"isClosed":false,"venueSymbol":"BTCUSDT","quoteAsset":"USDT","quoteAssetNote":"USDT is a stablecoin quote asset, not USD","lastUpdateUtc":"2026-12-30T11:07:42Z","lastUpdateMs":1798628862000}}
            """);
        var ok = PortfolioRisk.Api.Hubs.MarketHubEventSink.TryExtractPrice(PortfolioRisk.Api.Hubs.MarketEventKind.CandleUpdate, json.RootElement, out var price, out var asOf, out var source, out var delayed, out var quoteAsset);
        ok.Should().BeTrue();
        price.Should().Be(48771.02m);
        source.Should().Be("binance");
        delayed.Should().BeFalse();
        quoteAsset.Should().Be("USDT");
        asOf.Should().BeCloseTo(DateTimeOffset.Parse("2026-12-30T11:07:42Z"), TimeSpan.FromSeconds(1));
    }

    [Fact]
    public void Live_tick_asof_uses_tick_time_not_bucket_or_stale_date()
    {
        var (tracker, _, _) = CreateTracker(debounceMs: 60);
        var portfolio = Portfolio.Create(OrgA, "Crypto", null, "USD", null, DateTimeOffset.UtcNow);
        portfolio.Holdings.Add(Holding.Create(portfolio.Id, OrgA, "BTC-USD", 0.5m, 40000m));

        var tickTime = DateTimeOffset.Parse("2026-12-30T11:07:42Z");
        tracker.Upsert(new LivePriceSnapshot("BTC-USD", 50000m, tickTime, "binance", Delayed: false, QuoteAsset: "USDT"));

        var valuation = tracker.Compute(portfolio, tickTime.AddSeconds(5));

        valuation.ValuationAsOfUtc.Should().Be(tickTime);
        valuation.Freshness.Should().Be("live");
    }

    [Fact]
    public void Snapshot_asof_is_oldest_priced_holding_and_stale_when_no_recent_tick()
    {
        var (tracker, _, _) = CreateTracker(debounceMs: 60);
        var portfolio = Portfolio.Create(OrgA, "Mixed", null, "USD", null, DateTimeOffset.UtcNow);
        portfolio.Holdings.Add(Holding.Create(portfolio.Id, OrgA, "BTC-USD", 0.1m, 40000m));
        portfolio.Holdings.Add(Holding.Create(portfolio.Id, OrgA, "ETH-USD", 1m, 2000m));

        var newer = DateTimeOffset.Parse("2026-12-30T11:07:42Z");
        var older = DateTimeOffset.Parse("2026-12-30T11:06:30Z");
        tracker.Upsert(new LivePriceSnapshot("BTC-USD", 50000m, newer, "binance", Delayed: false, QuoteAsset: "USDT"));
        tracker.Upsert(new LivePriceSnapshot("ETH-USD", 3000m, older, "binance", Delayed: false, QuoteAsset: "USDT"));

        var valuation = tracker.Compute(portfolio, older.AddSeconds(5));
        valuation.ValuationAsOfUtc.Should().Be(older); // conservative: oldest
        valuation.Freshness.Should().Be("live");

        // No tick for >60s => not live
        var staleValuation = tracker.Compute(portfolio, newer.AddSeconds(120));
        staleValuation.Freshness.Should().Be("stale");
        staleValuation.Freshness.Should().NotBe("live");
    }

    private static Portfolio MakePortfolio(Guid orgId, string ticker, decimal qty, decimal avgCost)
    {
        var portfolio = Portfolio.Create(orgId, "Test", null, "USD", null, DateTimeOffset.UtcNow);
        portfolio.Holdings.Add(Holding.Create(portfolio.Id, orgId, ticker, qty, avgCost));
        return portfolio;
    }
}

public sealed class PortfolioHubTenantIsolationTests
{
    [Fact]
    public async Task SubscribePortfolio_rejects_when_portfolio_not_in_user_org()
    {
        var orgA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        var orgB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        var userId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var portfolioId = Guid.NewGuid();

        var repo = Substitute.For<IPortfolioRepository>();
        repo.FindAsync(portfolioId, orgB, Arg.Any<CancellationToken>()).Returns((Portfolio?)null);

        var scopeFactory = Substitute.For<IServiceScopeFactory>();
        var scope = Substitute.For<IServiceScope>();
        var sp = Substitute.For<IServiceProvider>();
        scopeFactory.CreateScope().Returns(scope);
        scope.ServiceProvider.Returns(sp);
        sp.GetService(typeof(IPortfolioRepository)).Returns(repo);

        var currentUser = Substitute.For<PortfolioRisk.Application.Abstractions.ICurrentUser>();
        currentUser.IsAuthenticated.Returns(true);
        currentUser.UserId.Returns(userId);
        currentUser.OrganizationId.Returns(orgB);
        currentUser.Principal.Returns(new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(new[]
        {
            new System.Security.Claims.Claim("sub", userId.ToString()),
            new System.Security.Claims.Claim("organization_id", orgB.ToString()),
        }, "Bearer")));

        var hub = new PortfolioRisk.Api.Hubs.PortfolioHub(currentUser, scopeFactory, NullLogger<PortfolioRisk.Api.Hubs.PortfolioHub>.Instance)
        {
            Context = new TestContext("conn-1", currentUser.Principal),
            Groups = Substitute.For<Microsoft.AspNetCore.SignalR.IGroupManager>(),
            Clients = Substitute.For<Microsoft.AspNetCore.SignalR.IHubCallerClients>(),
        };

        var act = async () => await hub.SubscribePortfolio(portfolioId);
        await act.Should().ThrowAsync<Microsoft.AspNetCore.SignalR.HubException>().WithMessage("portfolio_not_found");
        await hub.Groups.DidNotReceive().AddToGroupAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    private sealed class TestContext(string connectionId, System.Security.Claims.ClaimsPrincipal user) : Microsoft.AspNetCore.SignalR.HubCallerContext
    {
        public override string ConnectionId => connectionId;
        public override System.Security.Claims.ClaimsPrincipal User => user;
        public override string? UserIdentifier => user.FindFirst("sub")?.Value;
        public override IDictionary<object, object?> Items => new Dictionary<object, object?>();
        public override Microsoft.AspNetCore.Http.Features.IFeatureCollection Features => new Microsoft.AspNetCore.Http.Features.FeatureCollection();
        public override CancellationToken ConnectionAborted => CancellationToken.None;
        public override void Abort() { }
    }
}
