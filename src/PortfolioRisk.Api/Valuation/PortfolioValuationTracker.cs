using System.Collections.Concurrent;
using Microsoft.Extensions.Options;
using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Application.PortfolioValuation;
using PortfolioRisk.Application.PortfolioManagement;
using PortfolioRisk.Domain;

namespace PortfolioRisk.Api.Valuation;

public sealed class PortfolioValuationOptions
{
    public const string SectionName = "PortfolioValuation";
    public int DebounceMilliseconds { get; set; } = 1000;
    public int RiskRecalcIntervalSeconds { get; set; } = 60;
    public int LiveStaleAfterSeconds { get; set; } = 60;
    public bool Enabled { get; set; } = true;
}

/// <summary>
/// Fast path: coalesces price events per portfolio and publishes one valuation update
/// per debounce window. Never computes risk and never fabricates prices.
/// </summary>
public sealed class PortfolioValuationTracker(
    IServiceScopeFactory scopeFactory,
    IPortfolioValuationPublisher publisher,
    IOptions<PortfolioValuationOptions> options,
    ILogger<PortfolioValuationTracker> logger) : IPortfolioLivePriceStore, IMarketPriceObserver
{
    private readonly ConcurrentDictionary<string, LivePriceSnapshot> _prices = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<Guid, PortfolioValuationSnapshot> _valuations = new();
    private readonly ConcurrentDictionary<Guid, PortfolioRiskFreshnessSnapshot> _risk = new();
    private readonly ConcurrentDictionary<Guid, Guid> _portfolioOrganizations = new();
    private readonly ConcurrentDictionary<Guid, SemaphoreSlim> _pending = new();
    private readonly ConcurrentDictionary<Guid, byte> _dirty = new();

    public int DebounceMilliseconds => Math.Clamp(options.Value.DebounceMilliseconds, 100, 10_000);

    public void Upsert(LivePriceSnapshot price)
    {
        var key = price.Symbol.Trim().ToUpperInvariant();
        _prices.AddOrUpdate(key, price, (_, existing) =>
            // Do not move asOf/price backwards on out-of-order older events.
            price.AsOfUtc >= existing.AsOfUtc ? price : existing);
    }

    public LivePriceSnapshot? TryGet(string symbol) =>
        _prices.TryGetValue(symbol.Trim().ToUpperInvariant(), out var value) ? value : null;

    public PortfolioValuationSnapshot? TryGetValuation(Guid portfolioId) =>
        _valuations.TryGetValue(portfolioId, out var value) ? value : null;

    public PortfolioRiskFreshnessSnapshot GetRiskFreshness(Guid portfolioId)
    {
        if (_risk.TryGetValue(portfolioId, out var snapshot)) return snapshot with { IsStale = IsStale(portfolioId, snapshot) };
        return new PortfolioRiskFreshnessSnapshot(portfolioId, null, IsStale: false, Source: null, FreshnessLabel: "risk_not_computed");
    }

    public void RecordRiskComputed(Guid portfolioId, DateTimeOffset asOfUtc, string source) =>
        _risk[portfolioId] = new PortfolioRiskFreshnessSnapshot(portfolioId, asOfUtc, false, source, "computed");

    public IReadOnlyCollection<Guid> DirtyPortfolioIds() => _dirty.Keys.ToArray();
    public void ClearDirty(Guid portfolioId) => _dirty.TryRemove(portfolioId, out _);
    public bool TryGetOrganization(Guid portfolioId, out Guid organizationId) => _portfolioOrganizations.TryGetValue(portfolioId, out organizationId);

    public async ValueTask OnMarketPriceAsync(string symbol, decimal price, DateTimeOffset asOfUtc, string source, bool delayed, string? quoteAsset = null, CancellationToken cancellationToken = default)
    {
        if (!options.Value.Enabled) return;
        if (string.IsNullOrWhiteSpace(symbol) || price <= 0) return;
        Upsert(new LivePriceSnapshot(symbol.Trim().ToUpperInvariant(), price, asOfUtc, source, delayed, quoteAsset));

        List<Portfolio> affected;
        try
        {
            using var scope = scopeFactory.CreateScope();
            var tenantContext = scope.ServiceProvider.GetRequiredService<ITenantContext>();
            using var _ = tenantContext.BeginSystemContext("live valuation: resolve portfolios by ticker");
            var repo = scope.ServiceProvider.GetRequiredService<IPortfolioRepository>();
            affected = await repo.ListByHoldingTickerAsync(symbol, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Valuation lookup failed for {Symbol}", symbol);
            return;
        }

        var tenantCount = affected.Select(p => p.OrganizationId).Distinct().Count();
        logger.LogDebug("Valuation price {Symbol} affected portfolios={PortfolioCount} tenants={TenantCount}", symbol, affected.Count, tenantCount);
        foreach (var portfolio in affected)
            SchedulePortfolio(portfolio);
    }

    public void SchedulePortfolio(Portfolio portfolio)
    {
        _portfolioOrganizations[portfolio.Id] = portfolio.OrganizationId;
        _dirty[portfolio.Id] = 0;
        var gate = _pending.GetOrAdd(portfolio.Id, _ => new SemaphoreSlim(1, 1));
        if (!gate.Wait(0)) return; // already pending within debounce window
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(DebounceMilliseconds).ConfigureAwait(false);
                await FlushAsync(portfolio.Id).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Debounced valuation flush failed for {PortfolioId}", portfolio.Id);
            }
            finally
            {
                gate.Release();
            }
        });
    }

    public async Task FlushAsync(Guid portfolioId)
    {
        try
        {
            if (!_portfolioOrganizations.TryGetValue(portfolioId, out var orgId)) return;
            PortfolioRisk.Domain.Portfolio? portfolio;
            using (var scope = scopeFactory.CreateScope())
            {
                var tenantContext = scope.ServiceProvider.GetRequiredService<ITenantContext>();
                var repo = scope.ServiceProvider.GetRequiredService<IPortfolioRepository>();
                using (tenantContext.BeginSystemContext("live valuation: load portfolio for publish"))
                {
                    portfolio = await repo.FindAsync(portfolioId, orgId, CancellationToken.None).ConfigureAwait(false);
                }
            }
            if (portfolio is null) return;
            var snapshot = Compute(portfolio);
            _valuations[portfolioId] = snapshot;
            await publisher.PublishValuationAsync(snapshot, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Valuation publish failed for portfolio {PortfolioId}", portfolioId);
        }
    }

    public PortfolioValuationSnapshot Compute(Portfolio portfolio) => Compute(portfolio, DateTimeOffset.UtcNow);

    public PortfolioValuationSnapshot Compute(Portfolio portfolio, DateTimeOffset nowUtc)
    {
        var holdings = new List<PortfolioHoldingValuation>();
        decimal marketValue = 0m;
        decimal costBasis = 0m;
        var delayed = false;
        string? source = null;
        string? quoteAsset = null;
        var quoteAssetMixed = false;
        DateTimeOffset? oldestPriceAsOf = null;
        var pricedCount = 0;
        var holdingCount = 0;

        foreach (var holding in portfolio.Holdings.Where(h => h.OrganizationId == portfolio.OrganizationId))
        {
            holdingCount++;
            var cost = holding.AvgCost * holding.Quantity;
            costBasis += cost;
            if (TryGet(holding.Ticker) is { } price)
            {
                pricedCount++;
                var mv = price.Price * holding.Quantity;
                marketValue += mv;
                delayed = delayed || price.Delayed;
                source ??= price.Source;
                if (!string.IsNullOrWhiteSpace(price.QuoteAsset))
                {
                    if (quoteAsset is null) quoteAsset = price.QuoteAsset;
                    else if (!string.Equals(quoteAsset, price.QuoteAsset, StringComparison.OrdinalIgnoreCase)) quoteAssetMixed = true;
                }
                // Conservative: snapshot asOf = oldest asOf among priced holdings.
                if (oldestPriceAsOf is null || price.AsOfUtc < oldestPriceAsOf.Value)
                    oldestPriceAsOf = price.AsOfUtc;
                holdings.Add(new PortfolioHoldingValuation(holding.Id, holding.Ticker, holding.Quantity, holding.AvgCost, price.Price, mv, mv - cost, price.Delayed, price.AsOfUtc, price.QuoteAsset));
            }
            else
            {
                holdings.Add(new PortfolioHoldingValuation(holding.Id, holding.Ticker, holding.Quantity, holding.AvgCost, null, 0m, 0m, false, null));
            }
        }

        // No resolved prices => unknown freshness; never label "live" and never fabricate a priced total.
        if (pricedCount == 0)
        {
            return new PortfolioValuationSnapshot(
                portfolio.Id, portfolio.OrganizationId,
                MarketValue: null, CostBasis: costBasis, UnrealizedPnl: null, ReturnPct: null,
                ValuationAsOfUtc: null, Delayed: false, PriceSource: null, Freshness: "unknown", QuoteAsset: null,
                Holdings: holdings);
        }

        var pnl = marketValue - costBasis;
        var returnPct = costBasis > 0m ? pnl / costBasis * 100m : (decimal?)null;
        var freshness = delayed ? "delayed" : "live";
        // Guard: never claim live when the live overlay is stale.
        if (!delayed && freshness == "live" && oldestPriceAsOf is not null)
        {
            var staleAfter = TimeSpan.FromSeconds(Math.Clamp(options.Value.LiveStaleAfterSeconds, 5, 3600));
            if (nowUtc - oldestPriceAsOf.Value > staleAfter)
                freshness = "stale";
        }
        return new PortfolioValuationSnapshot(portfolio.Id, portfolio.OrganizationId, marketValue, costBasis, pnl, returnPct, oldestPriceAsOf, delayed, source, freshness, quoteAssetMixed ? null : quoteAsset, holdings);
    }

    public void RememberPortfolio(Portfolio portfolio) => _portfolioOrganizations[portfolio.Id] = portfolio.OrganizationId;

    private bool IsStale(Guid portfolioId, PortfolioRiskFreshnessSnapshot risk)
    {
        if (risk.RiskAsOfUtc is null) return _valuations.TryGetValue(portfolioId, out var v) && v.ValuationAsOfUtc.HasValue;
        return _valuations.TryGetValue(portfolioId, out var valuation) && valuation.ValuationAsOfUtc.HasValue && valuation.ValuationAsOfUtc.Value > risk.RiskAsOfUtc.Value;
    }

    /// <summary>
    /// Republishes valuation snapshots whose freshness changed to stale due to time passing
    /// (no new ticks). Does not compute risk and does not fabricate prices.
    /// </summary>
    public async Task RepublishStaleValuationsAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        var staleAfter = TimeSpan.FromSeconds(Math.Clamp(options.Value.LiveStaleAfterSeconds, 5, 3600));
        foreach (var kv in _valuations)
        {
            var current = kv.Value;
            if (current.Freshness != "live" || !current.ValuationAsOfUtc.HasValue) continue;
            if (now - current.ValuationAsOfUtc.Value <= staleAfter) continue;
            var stale = current with { Freshness = "stale" };
            if (_valuations.TryUpdate(kv.Key, stale, current))
            {
                try
                {
                    await publisher.PublishValuationAsync(stale, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Stale valuation republish failed for portfolio {PortfolioId}", kv.Key);
                }
            }
        }
    }

    // test seam
    public Task FlushNowAsync(Guid portfolioId) => FlushAsync(portfolioId);
}

public interface IMarketPriceObserver
{
    ValueTask OnMarketPriceAsync(string symbol, decimal price, DateTimeOffset asOfUtc, string source, bool delayed, string? quoteAsset = null, CancellationToken cancellationToken = default);
}
