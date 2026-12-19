using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PortfolioRisk.Application.Abstractions.AI;
using PortfolioRisk.Domain;
using PortfolioRisk.Infrastructure.Persistence;

namespace PortfolioRisk.Infrastructure.AI;

public sealed class GetPortfolioSummaryTool : IPortfolioSummaryTool
{
    private readonly PortfolioRiskDbContext _db;

    public GetPortfolioSummaryTool(PortfolioRiskDbContext db)
    {
        _db = db;
    }

    public string Name => "GetPortfolioSummary";

    public async Task<(string Json, object Payload)> ExecuteAsync(string userId, string organizationId, Guid portfolioId, CancellationToken cancellationToken = default)
    {
        if (!Guid.TryParse(userId, out _) || !Guid.TryParse(organizationId, out var orgGuid))
            throw new UnauthorizedAccessException("Invalid caller identity.");

        // Org comes from claims (controller/service passes it). Never accept org from client input.
        // Existence/ownership check is org-scoped: portfolio in another org is not accessible.
        var portfolio = await _db.Portfolios.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == portfolioId && p.OrganizationId == orgGuid, cancellationToken);
        if (portfolio is null)
        {
            // Distinguish "exists in another org" (forbidden) vs missing. Do not leak cross-org details beyond 403.
            var existsElsewhere = await _db.Portfolios.IgnoreQueryFilters().AsNoTracking()
                .AnyAsync(p => p.Id == portfolioId && p.OrganizationId != orgGuid, cancellationToken);
            if (existsElsewhere)
                throw new UnauthorizedAccessException("Forbidden: portfolio does not belong to the caller organization.");
            throw new KeyNotFoundException("Portfolio not found.");
        }

        var holdings = await _db.Holdings.AsNoTracking()
            .Where(h => h.PortfolioId == portfolioId && h.OrganizationId == orgGuid)
            .OrderBy(h => h.Ticker)
            .Select(h => new { h.Ticker, h.Quantity, h.AvgCost, h.Weight, h.AssetClass })
            .ToListAsync(cancellationToken);

        var latestRisk = await _db.RiskCalculations.AsNoTracking()
            .Where(r => r.PortfolioId == portfolioId && r.OrganizationId == orgGuid && r.Status == RiskCalculationStatuses.Completed)
            .OrderByDescending(r => r.CreatedAtUtc)
            .Select(r => new { r.Id, r.CreatedAtUtc, r.Method, r.CalculationVersion, r.ConfidenceLevel, r.TimeHorizon, r.PortfolioValue, r.ResultJson, r.MarketDataSource })
            .FirstOrDefaultAsync(cancellationToken);

        object? parsedResult = null;
        if (!string.IsNullOrWhiteSpace(latestRisk?.ResultJson))
        {
            try { parsedResult = JsonSerializer.Deserialize<JsonElement>(latestRisk.ResultJson); } catch { parsedResult = latestRisk.ResultJson; }
        }

        var payload = new
        {
            tool = Name,
            organizationId = orgGuid,
            portfolioId = portfolio.Id,
            portfolioName = portfolio.Name,
            baseCurrency = portfolio.Currency,
            holdings,
            latestRisk = latestRisk is null ? null : new
            {
                latestRisk.Id,
                latestRisk.CreatedAtUtc,
                latestRisk.Method,
                latestRisk.CalculationVersion,
                latestRisk.ConfidenceLevel,
                latestRisk.TimeHorizon,
                latestRisk.PortfolioValue,
                latestRisk.MarketDataSource,
                result = parsedResult,
            }
        };
        var json = JsonSerializer.Serialize(payload);
        return (json, payload);
    }
}
