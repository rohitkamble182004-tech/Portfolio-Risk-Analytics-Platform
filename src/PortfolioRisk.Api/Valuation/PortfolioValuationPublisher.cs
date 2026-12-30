using Microsoft.AspNetCore.SignalR;
using PortfolioRisk.Api.Hubs;
using PortfolioRisk.Application.PortfolioValuation;

namespace PortfolioRisk.Api.Valuation;

public sealed class PortfolioValuationPublisher(IHubContext<PortfolioHub> hub) : IPortfolioValuationPublisher
{
    public Task PublishValuationAsync(PortfolioValuationSnapshot valuation, CancellationToken cancellationToken = default)
    {
        var group = PortfolioHub.GroupName(valuation.PortfolioId);
        return hub.Clients.Group(group).SendAsync("portfolioValue", new
        {
            portfolioId = valuation.PortfolioId,
            marketValue = valuation.MarketValue,
            costBasis = valuation.CostBasis,
            unrealizedPnl = valuation.UnrealizedPnl,
            returnPct = valuation.ReturnPct,
            asOfUtc = valuation.ValuationAsOfUtc,
            valuationAsOfUtc = valuation.ValuationAsOfUtc,
            delayed = valuation.Delayed,
            freshness = valuation.Delayed ? "delayed" : "live",
            priceSource = valuation.PriceSource,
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
            }),
        }, cancellationToken);
    }

    public Task PublishRiskFreshnessAsync(Guid portfolioId, PortfolioRiskFreshnessSnapshot freshness, CancellationToken cancellationToken = default)
    {
        var group = PortfolioHub.GroupName(portfolioId);
        return hub.Clients.Group(group).SendAsync("portfolioRiskFreshness", freshness, cancellationToken);
    }
}
