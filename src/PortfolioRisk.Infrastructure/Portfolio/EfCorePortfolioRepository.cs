using Microsoft.EntityFrameworkCore;
using PortfolioRisk.Application.PortfolioManagement;
using PortfolioRisk.Domain;
using PortfolioRisk.Domain.Identity;
using PortfolioRisk.Infrastructure.Persistence;

namespace PortfolioRisk.Infrastructure.PortfolioManagement;

public sealed class EfCorePortfolioRepository(PortfolioRiskDbContext dbContext) : IPortfolioRepository
{
    public async Task<List<Portfolio>> ListAsync(Guid organizationId, CancellationToken cancellationToken = default) =>
        await dbContext.Portfolios
            .Include(p => p.Holdings)
            .Where(p => p.OrganizationId == organizationId)
            .OrderByDescending(p => p.CreatedAtUtc)
            .ToListAsync(cancellationToken);

    public async Task<List<Portfolio>> ListByHoldingTickerAsync(string ticker, CancellationToken cancellationToken = default)
    {
        var normalized = ticker.Trim().ToUpperInvariant();
        return await dbContext.Portfolios
            .Include(p => p.Holdings)
            .Where(p => p.Holdings.Any(h => h.Ticker == normalized))
            .ToListAsync(cancellationToken);
    }

    public Task<Portfolio?> FindAsync(Guid portfolioId, Guid organizationId, CancellationToken cancellationToken = default) =>
        dbContext.Portfolios
            .Include(p => p.Holdings)
            .FirstOrDefaultAsync(p => p.Id == portfolioId && p.OrganizationId == organizationId, cancellationToken);

    public Task<Portfolio?> FindForUpdateAsync(Guid portfolioId, Guid organizationId, CancellationToken cancellationToken = default) =>
        FindAsync(portfolioId, organizationId, cancellationToken);

    public Portfolio Add(Portfolio portfolio) => dbContext.Portfolios.Add(portfolio).Entity;

    public void Remove(Portfolio portfolio) => dbContext.Portfolios.Remove(portfolio);

    public Holding AddHolding(Holding holding) => dbContext.Holdings.Add(holding).Entity;

    public void RemoveHolding(Holding holding) => dbContext.Holdings.Remove(holding);

    public void ReplaceHoldings(Portfolio portfolio, IEnumerable<Holding> replacements)
    {
        var replacementList = replacements.ToList();
        var existing = portfolio.Holdings.ToList();
        dbContext.Holdings.RemoveRange(existing);
        portfolio.Holdings.Clear();
        dbContext.Holdings.AddRange(replacementList);
    }

    public void AddAudit(AuditEvent auditEvent) => dbContext.AuditLogs.Add(AuditLog.Create(EfCoreAuditStore.Sanitize(auditEvent)));

    public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new PortfolioConflictException("Portfolio was modified by another request.", "concurrency_conflict");
        }
        catch (DbUpdateException)
        {
            throw new PortfolioConflictException("The request conflicts with existing data.", "persistence_conflict");
        }
    }
}

public sealed class DailyPricePortfolioPriceProvider(PortfolioRiskDbContext dbContext) : IPortfolioPriceProvider
{
    public async Task<IReadOnlyDictionary<string, decimal>> GetLatestPricesAsync(
        IReadOnlyList<string> tickers,
        CancellationToken cancellationToken = default)
    {
        if (tickers.Count == 0) return new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        var requested = tickers.Select(t => t.Trim().ToUpperInvariant()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var rows = await dbContext.DailyPrices
            .Where(dp => requested.Contains(dp.Ticker))
            .ToListAsync(cancellationToken);

        var result = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in rows.GroupBy(r => r.Ticker, StringComparer.OrdinalIgnoreCase))
        {
            var latest = group.OrderByDescending(r => r.Date).FirstOrDefault();
            if (latest is not null) result[group.Key] = latest.Close;
        }
        return result;
    }
}
