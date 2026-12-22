using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using PortfolioRisk.Application.Abstractions.AI;

namespace PortfolioRisk.Infrastructure.AI;

public sealed class GetRecentNewsTool : INewsTool
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly AiOptions _options;
    public GetRecentNewsTool(IHttpClientFactory httpClientFactory, IOptions<AiOptions> options)
    {
        _httpClientFactory = httpClientFactory;
        _options = options.Value;
    }

    public string Name => "GetRecentNews";

    public async Task<(string Json, object Payload)> ExecuteAsync(string symbol, CancellationToken cancellationToken = default)
    {
        var normalized = (symbol ?? string.Empty).Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(normalized))
            throw new ArgumentException("Symbol is required.", nameof(symbol));

        if (string.IsNullOrWhiteSpace(_options.News.ApiKey))
        {
            var unavailable = new
            {
                tool = Name,
                symbol = normalized,
                status = "unavailable",
                unavailableReason = "news feed not configured",
                provider = _options.News.Provider,
                fundamentalsFeedConnected = false,
                headlines = Array.Empty<object>()
            };
            return (JsonSerializer.Serialize(unavailable), unavailable);
        }

        try
        {
            var client = _httpClientFactory.CreateClient("ai-news");
            var from = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-7)).ToString("yyyy-MM-dd");
            var to = DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd");
            var url = $"/company-news?symbol={Uri.EscapeDataString(normalized)}&from={from}&to={to}&token={Uri.EscapeDataString(_options.News.ApiKey)}";
            using var resp = await client.GetAsync(url, cancellationToken);
            var raw = await resp.Content.ReadAsStringAsync(cancellationToken);
            if (!resp.IsSuccessStatusCode)
            {
                var err = new { tool = Name, symbol = normalized, status = "unavailable", unavailableReason = $"news provider error ({(int)resp.StatusCode})", provider = _options.News.Provider, headlines = Array.Empty<object>() };
                return (JsonSerializer.Serialize(err), err);
            }

            using var doc = JsonDocument.Parse(raw);
            var items = new List<object>();
            if (doc.RootElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in doc.RootElement.EnumerateArray().Take(10))
                {
                    var headline = item.TryGetProperty("headline", out var h) ? h.GetString() : null;
                    var source = item.TryGetProperty("source", out var s) ? s.GetString() : null;
                    var dt = item.TryGetProperty("datetime", out var d) && d.TryGetInt64(out var unix)
                        ? DateTimeOffset.FromUnixTimeSeconds(unix).UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ")
                        : null;
                    var urlValue = item.TryGetProperty("url", out var u) ? u.GetString() : null;
                    if (string.IsNullOrWhiteSpace(headline)) continue;
                    items.Add(new { headline, source = source ?? _options.News.Provider, publishedAt = dt, url = urlValue, provider = _options.News.Provider });
                }
            }

            var payload = new
            {
                tool = Name,
                symbol = normalized,
                status = "ok",
                provider = _options.News.Provider,
                headlines = items
            };
            return (JsonSerializer.Serialize(payload), payload);
        }
        catch (Exception ex)
        {
            var err = new { tool = Name, symbol = normalized, status = "unavailable", unavailableReason = $"news feed error: {ex.GetType().Name}", provider = _options.News.Provider, headlines = Array.Empty<object>() };
            return (JsonSerializer.Serialize(err), err);
        }
    }
}
