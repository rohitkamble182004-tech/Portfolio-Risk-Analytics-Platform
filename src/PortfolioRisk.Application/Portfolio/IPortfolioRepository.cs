using PortfolioRisk.Domain;
using PortfolioRisk.Domain.Identity;

namespace PortfolioRisk.Application.PortfolioManagement;

public interface IPortfolioRepository
{
    Task<List<Portfolio>> ListAsync(Guid organizationId, CancellationToken cancellationToken = default);

    Task<List<Portfolio>> ListByHoldingTickerAsync(string ticker, CancellationToken cancellationToken = default);

    Task<Portfolio?> FindAsync(Guid portfolioId, Guid organizationId, CancellationToken cancellationToken = default);

    Task<Portfolio?> FindForUpdateAsync(Guid portfolioId, Guid organizationId, CancellationToken cancellationToken = default);

    Portfolio Add(Portfolio portfolio);

    void Remove(Portfolio portfolio);

    Holding AddHolding(Holding holding);

    void RemoveHolding(Holding holding);

    void ReplaceHoldings(Portfolio portfolio, IEnumerable<Holding> replacements);

    void AddAudit(AuditEvent auditEvent);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}

public interface IPortfolioPriceProvider
{
    Task<IReadOnlyDictionary<string, decimal>> GetLatestPricesAsync(
        IReadOnlyList<string> tickers,
        CancellationToken cancellationToken = default);
}
