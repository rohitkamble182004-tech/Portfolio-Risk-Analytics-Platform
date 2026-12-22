using System.Text.Json;
using PortfolioRisk.Application.Abstractions.AI;

namespace PortfolioRisk.Infrastructure.AI;

public sealed class ExplainMetricTool : IExplainMetricTool
{
    public string Name => "ExplainMetric";

    public Task<(string Json, object Payload)> ExecuteAsync(string metricName, CancellationToken cancellationToken = default)
    {
        var key = (metricName ?? string.Empty).Trim().ToLowerInvariant();
        var known = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase)
        {
            ["var"] = new { metric = "Value at Risk (VaR)", method = "Historical / Parametric / Monte Carlo (as selected by calculation)", window = "Calculation lookbackDays over trading-day returns", source = "Python risk engine output (authoritative). Market data source/as-of recorded on calculation." },
            ["cvar"] = new { metric = "Conditional VaR (CVaR/ES)", method = "Tail mean beyond VaR under selected calculation method", window = "Calculation lookbackDays", source = "Python risk engine output (authoritative)." },
            ["sharpe"] = new { metric = "Sharpe Ratio", method = "Annualized excess return / annualized volatility", window = "Calculation lookbackDays", source = "Python risk engine output (authoritative)." },
            ["sortino"] = new { metric = "Sortino Ratio", method = "Annualized excess return / annualized downside deviation (MAR)", window = "Calculation lookbackDays", source = "Python risk engine output (authoritative)." },
            ["beta"] = new { metric = "Beta", method = "Covariance(portfolio, benchmark) / variance(benchmark)", window = "Calculation lookbackDays", source = "Python risk engine output (authoritative)." },
            ["max_drawdown"] = new { metric = "Max Drawdown", method = "Peak-to-trough decline on cumulative return path", window = "Calculation lookbackDays", source = "Python risk engine output (authoritative)." },
        };

        if (!known.TryGetValue(key, out var explanation))
        {
            // Try common aliases
            if (key.Contains("drawdown")) explanation = known["max_drawdown"];
            else if (key.Contains("cvar") || key.Contains("expected shortfall")) explanation = known["cvar"];
            else if (key.Contains("var")) explanation = known["var"];
            else if (key.Contains("sharpe")) explanation = known["sharpe"];
            else if (key.Contains("sortino")) explanation = known["sortino"];
            else if (key.Contains("beta")) explanation = known["beta"];
        }

        var payload = new
        {
            tool = Name,
            metric = metricName,
            status = explanation is null ? "unavailable" : "ok",
            unavailableReason = explanation is null ? "No methodology entry found for the requested metric." : null,
            methodology = explanation,
            sourceDocument = "RISK_METHODOLOGY.md"
        };
        return Task.FromResult((JsonSerializer.Serialize(payload), (object)payload));
    }
}
