using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PortfolioRisk.Application.MarketData;

namespace PortfolioRisk.Api.Controllers;

[ApiController]
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/market")]
[Authorize]
public sealed class MarketDataController(IMarketDataProvider quotes) : ControllerBase
{
    [HttpGet("quotes")]
    public async Task<IActionResult> Quotes([FromQuery] string? symbols, CancellationToken cancellationToken)
    {
        var list = (symbols ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => s.ToUpperInvariant())
            .Distinct()
            .Take(10)
            .ToArray();

        if (list.Length == 0)
            list = ["AAPL", "MSFT", "SPY"]; // safe defaults

        var results = new List<object>(list.Length);
        foreach (var symbol in list)
        {
            try
            {
                var q = await quotes.GetQuoteAsync(symbol, cancellationToken).ConfigureAwait(false);
                var ok = q.Price > 0 && !string.Equals(q.DataStatus, "InvalidApiKey", StringComparison.OrdinalIgnoreCase);
                results.Add(new
                {
                    symbol = q.Symbol,
                    price = ok ? q.Price : (decimal?)null,
                    currency = q.Currency,
                    asOfUtc = q.AsOfUtc,
                    dataStatus = ok ? (q.DataStatus == "Realtime" ? "Delayed" : q.DataStatus) : q.DataStatus, // Finnhub free/quotes treated as delayed unless proven realtime
                    delayed = true,
                    provider = ok ? "Finnhub" : q.Provider,
                    available = ok
                });
            }
            catch
            {
                results.Add(new
                {
                    symbol,
                    price = (decimal?)null,
                    currency = "USD",
                    asOfUtc = (DateTimeOffset?)null,
                    dataStatus = "Unavailable",
                    delayed = true,
                    provider = "Finnhub",
                    available = false
                });
            }
        }

        return Ok(new { quotes = results, source = "Finnhub", delayed = true });
    }
}
