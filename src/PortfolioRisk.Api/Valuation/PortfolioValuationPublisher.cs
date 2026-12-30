using Microsoft.AspNetCore.SignalR;
using PortfolioRisk.Api.Hubs;
using PortfolioRisk.Application.PortfolioValuation;

namespace PortfolioRisk.Api.Valuation;

public sealed class PortfolioValuationPublisher(IHubContext<PortfolioHub> hub, ILogger<PortfolioValuationPublisher> logger) : IPortfolioValuationPublisher
{
    public async Task PublishValuationAsync(PortfolioValuationSnapshot valuation, CancellationToken cancellationToken = default)
    {
        var group = PortfolioHub.GroupName(valuation.PortfolioId);
        logger.LogDebug("Portfolio valuation publish: portfolio={PortfolioId} group={Group} freshness={Freshness} asOf={AsOfUtc}", valuation.PortfolioId, group, valuation.Freshness, valuation.ValuationAsOfUtc);
        await hub.Clients.Group(group).SendAsync("portfolioValue", new
        {
            portfolioId = valuation.PortfolioId,
            marketValue = valuation.MarketValue,
            costBasis = valuation.CostBasis,
            unrealizedPnl = valuation.UnrealizedPnl,
            returnPct = valuation.ReturnPct,
            asOfUtc = valuation.ValuationAsOfUtc,
            valuationAsOfUtc = valuation.ValuationAsOfUtc,
            delayed = valuation.Delayed,
            freshness = valuation.Freshness,
            priceSource = valuation.PriceSource,
            quoteAsset = valuation.QuoteAsset,
            quoteNote = valuation.QuoteAsset == "USDT" ? "USDT is a stablecoin quote asset, not USD" : null,
            holdings = valuation.Holdings.Select(h => new
            {
                holdingId = h.HoldingId,
                ticker = h.Ticker,
                quantity = h.Quantity,
                avgCost = h.AvgCost,
                price = h.Price,
                marketValue = h.MarketValue,
                unrealizedPnl = h.UnrealizedPnl,
                delayed = h.Delayed,
                priceAsOfUtc = h.PriceAsOfUtc,
                quoteAsset = h.QuoteAsset,
            }),
        }, cancellationToken);
    }

    public Task PublishRiskFreshnessAsync(Guid portfolioId, PortfolioRiskFreshnessSnapshot freshness, CancellationToken cancellationToken = default)
    {
        var group = PortfolioHub.GroupName(portfolioId);
        return hub.Clients.Group(group).SendAsync("portfolioRiskFreshness", freshness, cancellationToken);
    }
}
