using Microsoft.Extensions.Options;
using PortfolioRisk.Application.PortfolioValuation;

namespace PortfolioRisk.Api.Valuation;

/// <summary>
/// Slow path: recomputes portfolio risk on a fixed timer (never per tick).
/// Delegates to IPortfolioRiskRecalculator which reuses the existing gRPC advanced-risk engine path.
/// </summary>
public sealed class PortfolioRiskRecalculationService(
    IServiceScopeFactory scopeFactory,
    PortfolioValuationTracker tracker,
    IOptions<PortfolioValuationOptions> options,
    ILogger<PortfolioRiskRecalculationService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Clamp(options.Value.RiskRecalcIntervalSeconds, 15, 3600));
        using var timer = new PeriodicTimer(interval);
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            if (!options.Value.Enabled) continue;
            await tracker.RepublishStaleValuationsAsync(stoppingToken).ConfigureAwait(false);
            await RunOnceAsync(stoppingToken).ConfigureAwait(false);
        }
    }

    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        foreach (var portfolioId in tracker.DirtyPortfolioIds())
        {
            if (cancellationToken.IsCancellationRequested) break;
            var freshness = tracker.GetRiskFreshness(portfolioId);
            if (!freshness.IsStale && freshness.RiskAsOfUtc.HasValue) continue;
            if (!tracker.TryGetOrganization(portfolioId, out var organizationId)) continue;
            try
            {
                using var scope = scopeFactory.CreateScope();
                var recalculator = scope.ServiceProvider.GetRequiredService<IPortfolioRiskRecalculator>();
                var snapshot = await recalculator.RecalculateAsync(portfolioId, organizationId, cancellationToken).ConfigureAwait(false);
                if (snapshot is not null)
                {
                    tracker.RecordRiskComputed(portfolioId, snapshot.RiskAsOfUtc ?? DateTimeOffset.UtcNow, snapshot.Source ?? "unknown");
                    var publisher = scope.ServiceProvider.GetRequiredService<IPortfolioValuationPublisher>();
                    await publisher.PublishRiskFreshnessAsync(portfolioId, snapshot, cancellationToken).ConfigureAwait(false);
                    tracker.ClearDirty(portfolioId);
                }
            }
            catch (Exception ex)
            {
                // Never per-tick; timer path is best-effort. Valuation freshness remains honest.
                logger.LogWarning(ex, "Scheduled risk recalculation failed for portfolio {PortfolioId}", portfolioId);
            }
        }
    }
}
