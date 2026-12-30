using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PortfolioRisk.Api.Valuation;
using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Application.Authorization;
using PortfolioRisk.Application.PortfolioValuation;
using PortfolioRisk.Application.PortfolioManagement;

namespace PortfolioRisk.Api.Controllers;

[ApiController]
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/portfolios/{portfolioId:guid}")]
[Authorize]
public sealed class PortfolioValuationController(
    IPortfolioRepository portfolios,
    IPortfolioValuationPublisher publisher,
    PortfolioValuationTracker tracker,
    IServiceScopeFactory scopeFactory,
    ICurrentUser currentUser) : ControllerBase
{
    [HttpGet("valuation")]
    [Authorize(Policy = PermissionConstants.PortfolioRead)]
    public async Task<IActionResult> GetValuation(Guid portfolioId, CancellationToken cancellationToken)
    {
        var orgId = currentUser.OrganizationId;
        if (orgId is null) return Unauthorized();
        var portfolio = await portfolios.FindAsync(portfolioId, orgId.Value, cancellationToken).ConfigureAwait(false);
        if (portfolio is null) return NotFound();

        tracker.RememberPortfolio(portfolio);
        var valuation = tracker.TryGetValuation(portfolioId) ?? tracker.Compute(portfolio);
        var risk = tracker.GetRiskFreshness(portfolioId);
        var valuationIsStaleRisk = risk.RiskAsOfUtc.HasValue && valuation.ValuationAsOfUtc.HasValue && valuation.ValuationAsOfUtc.Value > risk.RiskAsOfUtc.Value;
        return Ok(new
        {
            portfolioId,
            valuation = new
            {
                marketValue = valuation.MarketValue,
                costBasis = valuation.CostBasis,
                unrealizedPnl = valuation.UnrealizedPnl,
                returnPct = valuation.ReturnPct,
                asOfUtc = valuation.ValuationAsOfUtc,
                delayed = valuation.Delayed,
                freshness = valuation.Freshness,
                priceSource = valuation.PriceSource,
                quoteAsset = valuation.QuoteAsset,
                quoteNote = valuation.QuoteAsset == "USDT" ? "USDT is a stablecoin quote asset, not USD" : null,
            },
            risk = new
            {
                asOfUtc = risk.RiskAsOfUtc,
                isStale = risk.IsStale || valuationIsStaleRisk,
                source = risk.Source,
                freshnessLabel = risk.RiskAsOfUtc is null ? "risk_not_computed" : (valuationIsStaleRisk ? "stale" : "current"),
            },
        });
    }

    /// <summary>
    /// Explicit user-requested risk recalculation. Never per-tick. Reuses existing gRPC risk engine path.
    /// </summary>
    [HttpPost("risk/recalculate")]
    [Authorize(Policy = PermissionConstants.RiskCalculate)]
    public async Task<IActionResult> RecalculateRisk(Guid portfolioId, CancellationToken cancellationToken)
    {
        var orgId = currentUser.OrganizationId;
        if (orgId is null) return Unauthorized();
        var portfolio = await portfolios.FindAsync(portfolioId, orgId.Value, cancellationToken).ConfigureAwait(false);
        if (portfolio is null) return NotFound();

        using var scope = scopeFactory.CreateScope();
        var recalculator = scope.ServiceProvider.GetRequiredService<IPortfolioRiskRecalculator>();
        var snapshot = await recalculator.RecalculateAsync(portfolioId, orgId.Value, cancellationToken).ConfigureAwait(false);
        if (snapshot is null) return Problem(title: "Risk recalculation unavailable", statusCode: StatusCodes.Status503ServiceUnavailable);

        tracker.RecordRiskComputed(portfolioId, snapshot.RiskAsOfUtc ?? DateTimeOffset.UtcNow, snapshot.Source ?? "unknown");
        await publisher.PublishRiskFreshnessAsync(portfolioId, snapshot, cancellationToken).ConfigureAwait(false);
        return Ok(new
        {
            portfolioId,
            riskAsOfUtc = snapshot.RiskAsOfUtc,
            source = snapshot.Source,
            isStale = false,
            freshnessLabel = "computed",
            cadence = "timer_or_explicit_request",
        });
    }
}
