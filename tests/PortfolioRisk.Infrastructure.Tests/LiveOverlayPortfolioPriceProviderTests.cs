using FluentAssertions;
using PortfolioRisk.Application.PortfolioValuation;
using PortfolioRisk.Application.PortfolioManagement;
using PortfolioRisk.Infrastructure.PortfolioManagement;
using Xunit;

namespace PortfolioRisk.Infrastructure.Tests;

public sealed class LiveOverlayPortfolioPriceProviderTests
{
    [Fact]
    public async Task Uses_live_tick_overlay_for_priced_ticker_and_keeps_unpriced_fallback()
    {
        var live = new FakeLivePriceStore(new Dictionary<string, LivePriceSnapshot>(StringComparer.OrdinalIgnoreCase)
        {
            ["BTC-USD"] = new LivePriceSnapshot("BTC-USD", 68000m, DateTimeOffset.UtcNow, "binance", false, "USDT")
        });
        var inner = new FakePriceProvider(new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase)
        {
            ["AAPL"] = 190m
        });
        var sut = new LiveOverlayPortfolioPriceProvider(inner, live);

        var prices = await sut.GetLatestPricesAsync(["BTC-USD", "AAPL", "MSFT"]);

        prices["BTC-USD"].Should().Be(68000m); // live overlay (0.5 * 68000 = 34000 at holding level)
        prices["AAPL"].Should().Be(190m);       // fallback
        prices.ContainsKey("MSFT").Should().BeFalse(); // unpriced, never fabricated
    }

    private sealed class FakeLivePriceStore(Dictionary<string, LivePriceSnapshot> prices) : IPortfolioLivePriceStore
    {
        public void Upsert(LivePriceSnapshot price) => prices[price.Symbol] = price;
        public LivePriceSnapshot? TryGet(string symbol) => prices.TryGetValue(symbol, out var p) ? p : null;
    }

    private sealed class FakePriceProvider(Dictionary<string, decimal> prices) : IPortfolioPriceProvider
    {
        public Task<IReadOnlyDictionary<string, decimal>> GetLatestPricesAsync(IReadOnlyList<string> tickers, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyDictionary<string, decimal>>(prices);
    }
}
