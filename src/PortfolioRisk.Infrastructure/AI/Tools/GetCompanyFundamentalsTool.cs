using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PortfolioRisk.Application.Abstractions.AI;
using PortfolioRisk.Infrastructure.Persistence;

namespace PortfolioRisk.Infrastructure.AI;

public sealed class GetCompanyFundamentalsTool : ICompanyFundamentalsTool
{
    private readonly PortfolioRiskDbContext _db;
    public GetCompanyFundamentalsTool(PortfolioRiskDbContext db) { _db = db; }
    public string Name => "GetCompanyFundamentals";

    public async Task<(string Json, object Payload)> ExecuteAsync(string userId, string organizationId, string symbol, CancellationToken cancellationToken = default)
    {
        if (!Guid.TryParse(userId, out _) || !Guid.TryParse(organizationId, out var orgGuid))
            throw new UnauthorizedAccessException("Invalid caller identity.");
        if (string.IsNullOrWhiteSpace(symbol))
            throw new ArgumentException("Symbol is required.", nameof(symbol));

        var normalized = symbol.Trim().ToUpperInvariant();

        // Org-scoped holdings check (never expose another org's holdings).
        var inOrgHoldings = await _db.Holdings.AsNoTracking()
            .Where(h => h.OrganizationId == orgGuid && h.Ticker == normalized)
            .Select(h => new { h.Ticker, h.AssetClass })
            .FirstOrDefaultAsync(cancellationToken);

        // Global reference security (non-org data) - only identity, no fundamentals.
        var security = await _db.Securities.AsNoTracking()
            .Where(s => s.Ticker == normalized)
            .Select(s => new { s.Ticker, s.Name, s.Exchange, s.Currency })
            .FirstOrDefaultAsync(cancellationToken);

        if (inOrgHoldings is null && security is null)
        {
            var existsInOtherOrg = await _db.Holdings.IgnoreQueryFilters().AsNoTracking()
                .AnyAsync(h => h.OrganizationId != orgGuid && h.Ticker == normalized, cancellationToken);
            if (existsInOtherOrg)
                throw new UnauthorizedAccessException("Forbidden: symbol data does not belong to the caller organization.");
        }

        var payload = new
        {
            tool = Name,
            organizationId = orgGuid,
            symbol = normalized,
            status = "unavailable",
            unavailableReason = "Fundamentals feed not connected. No stored fundamentals data is available for this symbol.",
            fundamentalsFeedConnected = false,
            storedIdentity = (security is null && inOrgHoldings is null) ? null : new
            {
                ticker = normalized,
                name = security?.Name,
                exchange = security?.Exchange,
                assetClass = inOrgHoldings?.AssetClass,
                currency = security?.Currency
            },
            fundamentals = (object?)null
        };

        return (JsonSerializer.Serialize(payload), payload);
    }
}
