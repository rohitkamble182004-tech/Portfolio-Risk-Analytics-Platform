namespace PortfolioRisk.Application.PortfolioValuation;

public sealed record LivePriceSnapshot(
    string Symbol,
    decimal Price,
    DateTimeOffset AsOfUtc,
    string Source,
    bool Delayed,
    string? QuoteAsset = null);

public sealed record PortfolioValuationSnapshot(
    Guid PortfolioId,
    Guid OrganizationId,
    decimal? MarketValue,
    decimal CostBasis,
    decimal? UnrealizedPnl,
    decimal? ReturnPct,
    DateTimeOffset? ValuationAsOfUtc,
    bool Delayed,
    string? PriceSource,
    string Freshness,
    string? QuoteAsset,
    IReadOnlyList<PortfolioHoldingValuation> Holdings);

public sealed record PortfolioHoldingValuation(
    Guid HoldingId,
    string Ticker,
    decimal Quantity,
    decimal AvgCost,
    decimal? Price,
    decimal MarketValue,
    decimal UnrealizedPnl,
    bool Delayed,
    DateTimeOffset? PriceAsOfUtc,
    string? QuoteAsset = null);

public sealed record PortfolioRiskFreshnessSnapshot(
    Guid PortfolioId,
    DateTimeOffset? RiskAsOfUtc,
    bool IsStale,
    string? Source,
    string FreshnessLabel);

public sealed record PortfolioLiveState(
    PortfolioValuationSnapshot? Valuation,
    PortfolioRiskFreshnessSnapshot Risk);

public interface IPortfolioLivePriceStore
{
    void Upsert(LivePriceSnapshot price);
    LivePriceSnapshot? TryGet(string symbol);
}

public interface IPortfolioValuationPublisher
{
    Task PublishValuationAsync(PortfolioValuationSnapshot valuation, CancellationToken cancellationToken = default);
    Task PublishRiskFreshnessAsync(Guid portfolioId, PortfolioRiskFreshnessSnapshot freshness, CancellationToken cancellationToken = default);
}

public interface IPortfolioRiskRecalculator
{
    Task<PortfolioRiskFreshnessSnapshot?> RecalculateAsync(Guid portfolioId, CancellationToken cancellationToken = default);
    Task<PortfolioRiskFreshnessSnapshot?> RecalculateAsync(Guid portfolioId, Guid organizationId, CancellationToken cancellationToken = default);
}
