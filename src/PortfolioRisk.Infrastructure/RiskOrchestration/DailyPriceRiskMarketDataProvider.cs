using System.Globalization;
using Microsoft.EntityFrameworkCore;
using PortfolioRisk.Application.RiskOrchestration;
using PortfolioRisk.Infrastructure.Persistence;

namespace PortfolioRisk.Infrastructure.RiskOrchestration;

public sealed class DailyPriceRiskMarketDataProvider(PortfolioRiskDbContext dbContext) : IRiskMarketDataProvider
{
    private const string Source = "daily_prices";
    private const string NoData = "no_data";

    public async Task<RiskMarketDataSnapshot> GetPriceHistoryAsync(
        IReadOnlyList<string> tickers,
        int lookbackDays,
        CancellationToken cancellationToken = default)
    {
        if (tickers.Count == 0) return Empty();

        // Preserve the caller's ticker spelling for output while using normalized keys only for DB matching.
        var requestedByKey = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var ticker in tickers)
        {
            if (string.IsNullOrWhiteSpace(ticker)) continue;
            var original = ticker.Trim();
            requestedByKey.TryAdd(original.ToUpperInvariant(), original);
        }
        if (requestedByKey.Count == 0) return Empty();

        var keys = requestedByKey.Keys.ToList();
        var rows = await dbContext.DailyPrices
            .AsNoTracking()
            .Where(dp => keys.Contains(dp.Ticker.ToUpper()))
            .ToListAsync(cancellationToken);

        // FastAPI MarketDataService emits adjusted-close prices, drops empty per-ticker data, then log_returns
        // applies complete-case alignment. Select the latest LookbackDays per ticker before intersecting dates.
        var groups = rows
            .GroupBy(point => point.Ticker.ToUpperInvariant(), StringComparer.OrdinalIgnoreCase)
            .Where(group => requestedByKey.ContainsKey(group.Key))
            .Select(group => (
                Key: group.Key,
                Ticker: requestedByKey[group.Key],
                Points: group
                    .GroupBy(point => point.Date)
                    .Select(dateGroup => dateGroup.First())
                    .OrderByDescending(point => point.Date)
                    .Take(lookbackDays)
                    .OrderBy(point => point.Date)
                    .ToList()))
            .Where(group => group.Points.Count > 0)
            .ToList();
        if (groups.Count == 0) return Empty();

        // log_returns requires complete cases. Only shared dates remain; no prices or dates are synthesized.
        var commonDates = groups[0].Points.Select(point => point.Date).ToHashSet();
        foreach (var group in groups.Skip(1))
        {
            commonDates.IntersectWith(group.Points.Select(point => point.Date));
        }

        var selectedDates = commonDates.OrderBy(date => date).ToList();
        if (selectedDates.Count < 2) return Empty();

        var output = new List<RiskPriceSeries>();
        foreach (var group in groups.OrderBy(group => keys.FindIndex(key => key == group.Key)))
        {
            var pointsByDate = group.Points.ToDictionary(point => point.Date);
            if (selectedDates.Any(date => pointsByDate[date].Close <= 0m))
            {
                throw new RiskInsufficientDataException("Aligned market data contains non-positive prices; no prices are synthesized.");
            }
            output.Add(new RiskPriceSeries(
                group.Ticker,
                selectedDates.Select(date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ToList(),
                selectedDates.Select(date => (double)pointsByDate[date].Close).ToList()));
        }

        var asOf = selectedDates[^1].ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return new RiskMarketDataSnapshot(output, Source, asOf, IsSynthetic: false);
    }

    private static RiskMarketDataSnapshot Empty() => new([], Source, NoData, IsSynthetic: false);
}
