using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PortfolioRisk.Application.Abstractions.AI;
using PortfolioRisk.Domain;
using PortfolioRisk.Infrastructure.Persistence;

namespace PortfolioRisk.Infrastructure.AI;

public sealed class GetRiskMetricsTool : IRiskMetricsTool
{
    private readonly PortfolioRiskDbContext _db;
    public GetRiskMetricsTool(PortfolioRiskDbContext db) { _db = db; }
    public string Name => "GetRiskMetrics";

    // Methodology text is sourced from RISK_METHODOLOGY.md (no math in .NET; metadata only).
    private static readonly IReadOnlyDictionary<string, object> Methodology = new Dictionary<string, object>
    {
        ["var"] = new { metric = "VaR/CVaR", method = "historical|parametric|monte_carlo (per calculation)", window = "lookbackDays from calculation; trading-day returns", source = "Python risk engine (authoritative); prices from market-data provider recorded on calculation", unavailableBehavior = "If engine returns insufficient_data/unavailable, metric is not shown as a number." },
        ["sharpe"] = new { metric = "Sharpe", method = "annualized from period returns and risk-free rate", window = "lookbackDays", source = "Python risk engine output", unavailableBehavior = "Returned as unavailable when insufficient data." },
        ["sortino"] = new { metric = "Sortino", method = "annualized downside-deviation (MAR configurable)", window = "lookbackDays", source = "Python risk engine output", unavailableBehavior = "Returned as unavailable when insufficient downside sample." },
        ["max_drawdown"] = new { metric = "Max Drawdown", method = "peak-to-trough on cumulative return path", window = "lookbackDays", source = "Python risk engine output", unavailableBehavior = "Returned as unavailable when insufficient data." },
        ["beta"] = new { metric = "Beta", method = "covariance(asset, benchmark)/variance(benchmark)", window = "lookbackDays", source = "Python risk engine output; benchmark from request/portfolio", unavailableBehavior = "Returned as unavailable when benchmark data missing." },
        ["data_source"] = new { note = "Market data source/as-of are recorded per calculation. Delayed/EOD data must not be labeled live." }
    };

    public async Task<(string Json, object Payload)> ExecuteAsync(string userId, string organizationId, Guid portfolioId, CancellationToken cancellationToken = default)
    {
        if (!Guid.TryParse(userId, out _) || !Guid.TryParse(organizationId, out var orgGuid))
            throw new UnauthorizedAccessException("Invalid caller identity.");

        var portfolio = await _db.Portfolios.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == portfolioId && p.OrganizationId == orgGuid, cancellationToken);
        if (portfolio is null)
        {
            var existsElsewhere = await _db.Portfolios.IgnoreQueryFilters().AsNoTracking()
                .AnyAsync(p => p.Id == portfolioId && p.OrganizationId != orgGuid, cancellationToken);
            if (existsElsewhere) throw new UnauthorizedAccessException("Forbidden: portfolio does not belong to the caller organization.");
            throw new KeyNotFoundException("Portfolio not found.");
        }

        var latestRisk = await _db.RiskCalculations.AsNoTracking()
            .Where(r => r.PortfolioId == portfolioId && r.OrganizationId == orgGuid && r.Status == RiskCalculationStatuses.Completed)
            .OrderByDescending(r => r.CreatedAtUtc)
            .Select(r => new
            {
                r.Id, r.CreatedAtUtc, r.Method, r.CalculationVersion, r.EngineVersion,
                r.ConfidenceLevel, r.TimeHorizon, r.LookbackDays, r.PortfolioValue,
                r.MarketDataSource, r.MarketDataAsOfReference, r.MarketDataIsSynthetic,
                r.ResultJson, r.WarningsJson, r.ValidationErrorsJson
            })
            .FirstOrDefaultAsync(cancellationToken);

        object? parsedResult = null;
        if (!string.IsNullOrWhiteSpace(latestRisk?.ResultJson))
            try { parsedResult = JsonSerializer.Deserialize<JsonElement>(latestRisk.ResultJson); } catch { parsedResult = latestRisk.ResultJson; }

        var payload = new
        {
            tool = Name,
            organizationId = orgGuid,
            portfolioId = portfolio.Id,
            portfolioName = portfolio.Name,
            baseCurrency = portfolio.Currency,
            status = latestRisk is null ? "unavailable" : "ok",
            unavailableReason = latestRisk is null ? "No completed risk calculation found for this portfolio." : null,
            latestRisk = latestRisk is null ? null : new
            {
                latestRisk.Id,
                latestRisk.CreatedAtUtc,
                latestRisk.Method,
                latestRisk.CalculationVersion,
                latestRisk.EngineVersion,
                latestRisk.ConfidenceLevel,
                latestRisk.TimeHorizon,
                latestRisk.LookbackDays,
                latestRisk.PortfolioValue,
                latestRisk.MarketDataSource,
                latestRisk.MarketDataAsOfReference,
                latestRisk.MarketDataIsSynthetic,
                result = parsedResult,
                latestRisk.WarningsJson,
                latestRisk.ValidationErrorsJson
            },
            methodology = Methodology
        };

        return (JsonSerializer.Serialize(payload), payload);
    }
}
