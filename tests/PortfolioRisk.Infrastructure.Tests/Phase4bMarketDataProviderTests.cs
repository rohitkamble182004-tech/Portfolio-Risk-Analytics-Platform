using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using PortfolioRisk.Infrastructure.Persistence;
using PortfolioRisk.Infrastructure.RiskOrchestration;
using Xunit;

namespace PortfolioRisk.Infrastructure.Tests;

public sealed class Phase4bMarketDataProviderTests(Phase3PostgresFixture fixture) : IClassFixture<Phase3PostgresFixture>
{
    [Fact]
    public async Task Aligned_positive_daily_prices_preserve_requested_found_order_dates_window_source_asof_and_synthetic_false()
    {
        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var tickerA = "A" + suffix;
        var tickerB = "B" + suffix;
        var tickerMissing = "M" + suffix;
        tickerA.Length.Should().BeLessThanOrEqualTo(10);
        tickerB.Length.Should().BeLessThanOrEqualTo(10);

        await using var db = fixture.CreateContext();
        await InsertSecurityAsync(db, tickerA);
        await InsertSecurityAsync(db, tickerB);
        foreach (var ticker in new[] { tickerA, tickerB })
        {
            for (var day = 1; day <= 5; day++)
            {
                var date = new DateOnly(2024, 1, day);
                var close = ticker == tickerA ? 100m + day : 200m + day;
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    insert into daily_prices (ticker, date, open, high, low, close, volume, adj_close)
                    values ({ticker}, {date}, {close}, {close}, {close}, {close}, 1000, {close})
                    """);
            }
        }

        var provider = new DailyPriceRiskMarketDataProvider(db);
        var snapshot = await provider.GetPriceHistoryAsync([tickerB, tickerA.ToLowerInvariant(), tickerMissing], lookbackDays: 3);

        snapshot.Source.Should().Be("daily_prices");
        snapshot.AsOfReference.Should().Be("2024-01-05");
        snapshot.IsSynthetic.Should().BeFalse();
        snapshot.PriceSeries.Select(p => p.Ticker).Should().Equal([tickerB, tickerA.ToLowerInvariant()]); // requested/found order; missing ticker is not fabricated
        snapshot.PriceSeries.Should().OnlyContain(p => p.Prices.Count == 3 && p.Dates.Count == 3);
        snapshot.PriceSeries.Should().OnlyContain(p => p.Dates.SequenceEqual(new[] { "2024-01-03", "2024-01-04", "2024-01-05" }));
        snapshot.PriceSeries[0].Prices.Should().Equal([203d, 204d, 205d]);
        snapshot.PriceSeries[1].Prices.Should().Equal([103d, 104d, 105d]);
    }

    [Fact]
    public async Task Shared_dates_are_used_without_synthesizing_prices_and_empty_results_are_explicit()
    {
        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var tickerA = "A" + suffix;
        var tickerB = "B" + suffix;

        await using var db = fixture.CreateContext();
        await InsertSecurityAsync(db, tickerA);
        await InsertSecurityAsync(db, tickerB);
        var date1 = new DateOnly(2024, 2, 1);
        var date2 = new DateOnly(2024, 2, 2);
        var date3 = new DateOnly(2024, 2, 3);
        await InsertPriceAsync(db, tickerA, date1, 100m);
        await InsertPriceAsync(db, tickerA, date2, 101m);
        await InsertPriceAsync(db, tickerA, date3, 102m);
        await InsertPriceAsync(db, tickerB, date1, 200m);
        await InsertPriceAsync(db, tickerB, date3, 202m);

        var provider = new DailyPriceRiskMarketDataProvider(db);
        var snapshot = await provider.GetPriceHistoryAsync([tickerA, tickerB], 10);
        snapshot.PriceSeries.Should().OnlyContain(p => p.Dates.SequenceEqual(new[] { "2024-02-01", "2024-02-03" }));
        snapshot.PriceSeries.Single(p => p.Ticker == tickerA).Prices.Should().Equal([100d, 102d]);
        snapshot.PriceSeries.Single(p => p.Ticker == tickerB).Prices.Should().Equal([200d, 202d]);
        snapshot.PriceSeries.Should().OnlyContain(p => p.Prices.Count == p.Dates.Count && p.Prices.Count == 2);

        var empty = await provider.GetPriceHistoryAsync(["NOPE"], 252);
        empty.PriceSeries.Should().BeEmpty();
        empty.Source.Should().Be("daily_prices");
        empty.AsOfReference.Should().Be("no_data");
        empty.IsSynthetic.Should().BeFalse(); // absence is explicit; nothing synthetic is emitted
    }

    private static Task<int> InsertSecurityAsync(PortfolioRiskDbContext db, string ticker) =>
        db.Database.ExecuteSqlInterpolatedAsync($"insert into securities (ticker, name, exchange, currency, last_synced_at) values ({ticker}, 'Phase4B', 'TEST', 'USD', now())");

    private static Task<int> InsertPriceAsync(PortfolioRiskDbContext db, string ticker, DateOnly date, decimal close) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            insert into daily_prices (ticker, date, open, high, low, close, volume, adj_close)
            values ({ticker}, {date}, {close}, {close}, {close}, {close}, 1000, {close})
            """);
}
