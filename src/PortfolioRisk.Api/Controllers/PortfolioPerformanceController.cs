using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Application.Authorization;
using PortfolioRisk.Domain.Identity;
using PortfolioRisk.Infrastructure.Persistence;

namespace PortfolioRisk.Api.Controllers;

[ApiController]
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/portfolios/{portfolioId:guid}/performance")]
[Authorize]
public sealed class PortfolioPerformanceController(PortfolioRiskDbContext db, ITenantContext tenantContext) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = PermissionConstants.PortfolioRead)]
    public async Task<IActionResult> Get(Guid portfolioId, [FromQuery] string range = "1M", CancellationToken cancellationToken = default)
    {
        var normalizedRange = (range ?? "1M").Trim().ToUpperInvariant();
        var (from, maxPoints) = normalizedRange switch
        {
            "1M" => (DateOnly.FromDateTime(DateTime.UtcNow.Date.AddMonths(-1)), 40),
            "3M" => (DateOnly.FromDateTime(DateTime.UtcNow.Date.AddMonths(-3)), 100),
            "1Y" => (DateOnly.FromDateTime(DateTime.UtcNow.Date.AddYears(-1)), 370),
            "ALL" => (DateOnly.FromDateTime(DateTime.UtcNow.Date.AddYears(-5)), 2000),
            _ => (DateOnly.MinValue, 0)
        };
        if (maxPoints == 0)
            return Problem(title: "Invalid range", detail: "range must be one of 1M, 3M, 1Y, ALL.", statusCode: StatusCodes.Status400BadRequest);

        var orgId = tenantContext.OrganizationId;
        var portfolio = await db.Portfolios.AsNoTracking()
            .Include(p => p.Holdings)
            .FirstOrDefaultAsync(p => p.Id == portfolioId && p.OrganizationId == orgId, cancellationToken);
        if (portfolio is null) return NotFound();

        var holdings = portfolio.Holdings.Where(h => h.Quantity > 0).ToList();
        if (holdings.Count == 0)
            return Ok(new { status = "empty", reason = "No holdings.", points = Array.Empty<object>() });

        var tickers = holdings.Select(h => h.Ticker).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var prices = await db.DailyPrices.AsNoTracking()
            .Where(p => tickers.Contains(p.Ticker) && p.Date >= from)
            .OrderBy(p => p.Date)
            .Select(p => new { p.Ticker, p.Date, p.Close })
            .ToListAsync(cancellationToken);

        var byDate = prices
            .GroupBy(p => p.Date)
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                decimal total = 0m;
                var hasAny = false;
                foreach (var h in holdings)
                {
                    var px = g.FirstOrDefault(x => string.Equals(x.Ticker, h.Ticker, StringComparison.OrdinalIgnoreCase));
                    if (px != null) { total += px.Close * h.Quantity; hasAny = true; }
                }
                return new { date = g.Key, marketValue = total, hasAny };
            })
            .Where(x => x.hasAny)
            .ToList();

        if (byDate.Count < 2)
            return Ok(new { status = "insufficient_data", reason = "Fewer than 2 valuation points in range.", points = Array.Empty<object>() });

        // Quality gate: reject flat/constant series (no fabricated-looking flat line)
        var values = byDate.Select(x => (double)x.marketValue).ToList();
        var distinct = values.Distinct().Count();
        var min = values.Min();
        var max = values.Max();
        var flat = distinct <= 1 || (max > 0 && ((max - min) / max) < 0.000001);
        if (flat)
            return Ok(new { status = "insufficient_data", reason = "Valuation series is flat/degraded; refusing to display fabricated line.", points = Array.Empty<object>() });

        var baseValue = byDate.First().marketValue;
        var points = byDate.Select(x => new
        {
            date = x.date.ToString("yyyy-MM-dd"),
            marketValue = Math.Round(x.marketValue, 2),
            returnPct = baseValue == 0 ? 0m : Math.Round(((x.marketValue - baseValue) / baseValue) * 100m, 4)
        }).ToList();

        return Ok(new { status = "ok", reason = (string?)null, range = normalizedRange, points });
    }
}
