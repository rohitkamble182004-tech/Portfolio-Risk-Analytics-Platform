using Microsoft.Extensions.Logging;
using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Application.MarketData.Candles;
using PortfolioRisk.Application.PortfolioValuation;
using PortfolioRisk.Application.PortfolioManagement;
using PortfolioRisk.Infrastructure.Persistence;
using PortfolioRisk.RiskGrpc;
using PortfolioRisk.RiskGrpc.V1;

namespace PortfolioRisk.Infrastructure.PortfolioManagement;

/// <summary>
/// Explicit/timer-driven risk recalculation. Reuses existing gRPC advanced-risk engine path.
/// No risk math is duplicated.
/// </summary>
public sealed class PortfolioRiskRecalculator(
    IPortfolioRepository repository,
    RiskEngineGrpcClient grpc,
    ICandleProviderRouter candles,
    ITenantContext tenantContext,
    ILogger<PortfolioRiskRecalculator> logger) : IPortfolioRiskRecalculator
{
    public async Task<PortfolioRiskFreshnessSnapshot?> RecalculateAsync(Guid portfolioId, CancellationToken cancellationToken = default)
    {
        logger.LogWarning("Portfolio risk recalculation requires organization scope for {PortfolioId}", portfolioId);
        return await Task.FromResult<PortfolioRiskFreshnessSnapshot?>(null);
    }

    public async Task<PortfolioRiskFreshnessSnapshot?> RecalculateAsync(Guid portfolioId, Guid organizationId, CancellationToken cancellationToken = default)
    {
        PortfolioRisk.Domain.Portfolio? portfolio;
        using (tenantContext.BeginSystemContext("risk recalc: load portfolio"))
        {
            portfolio = await repository.FindAsync(portfolioId, organizationId, cancellationToken).ConfigureAwait(false);
        }
        if (portfolio is null || portfolio.Holdings.Count == 0) return null;

        var request = BuildRequest(portfolio);
        await EnrichAsync(request, cancellationToken).ConfigureAwait(false);
        if (request.Instruments.Count == 0 || request.Instruments.All(i => i.Prices.Count == 0))
            return null;

        var response = await grpc.CalculateAdvancedRiskAsync(request, cancellationToken).ConfigureAwait(false);
        var asOf = DateTimeOffset.UtcNow;
        var source = !string.IsNullOrWhiteSpace(request.DataSource) ? request.DataSource : "market_data_service";
        return new PortfolioRiskFreshnessSnapshot(portfolioId, asOf, false, source, "computed");
    }

    internal static AdvancedRiskRequest BuildRequest(PortfolioRisk.Domain.Portfolio portfolio)
    {
        var request = new AdvancedRiskRequest
        {
            RequestId = Guid.NewGuid().ToString("N"),
            CorrelationId = Guid.NewGuid().ToString("N"),
            PortfolioId = portfolio.Id.ToString(),
            Window = "1Y",
            Frequency = "daily",
            Confidence = 0.95,
            Benchmark = portfolio.Benchmark ?? string.Empty,
            BaseCurrency = portfolio.Currency ?? "USD",
            RiskFreeRate = 0,
            HorizonDays = 1,
            MissingDataPolicy = "REJECT",
            MonteCarloPaths = 10000,
            DataSource = "market_data_service",
            Methodology = "m4-quant-v1",
        };
        request.Instruments.AddRange(portfolio.Holdings.Select(h => new AdvancedInstrument
        {
            Symbol = h.Ticker,
            AssetClass = h.AssetClass ?? "equity",
            Currency = portfolio.Currency ?? "USD",
        }));
        return request;
    }

    // Minimal glue: load price series via existing candle provider; no risk math.
    private async Task EnrichAsync(AdvancedRiskRequest request, CancellationToken cancellationToken)
    {
        var usedSources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var instrument in request.Instruments)
        {
            if (instrument.Prices.Count > 0 || string.IsNullOrWhiteSpace(instrument.Symbol))
                continue;

            var to = DateOnly.FromDateTime(DateTime.UtcNow);
            var from = to.AddDays(-365);
            var series = await candles.GetDailyAsync(instrument.Symbol, from, to, cancellationToken).ConfigureAwait(false);
            if (series.Status != CandleSeriesStatus.Ok || series.Bars.Count == 0)
                continue;

            instrument.Prices.AddRange(series.Bars.Select(b => (double)b.Close));
            instrument.Timestamps.AddRange(series.Bars.Select(b => b.Date.ToString("yyyy-MM-dd")));
            usedSources.Add(series.Source);
            if (string.IsNullOrWhiteSpace(instrument.Currency))
                instrument.Currency = string.IsNullOrWhiteSpace(series.Currency) ? request.BaseCurrency : series.Currency;
        }

        if (usedSources.Count > 0)
            request.DataSource = string.Join("+", usedSources.OrderBy(s => s));
    }
}
