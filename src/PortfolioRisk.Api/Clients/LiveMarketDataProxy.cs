using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace PortfolioRisk.Api.Clients;

public interface ILiveMarketDataProxy
{
    Task<JsonElement?> GetAsync(string path, Guid organizationId, CancellationToken cancellationToken, params (string Key, string Value)[] query);
}

public sealed class MarketDataServiceOptions
{
    public string BaseUrl { get; set; } = "http://127.0.0.1:8001";
    public int TimeoutSeconds { get; set; } = 20;
}

/// <summary>
/// Internal-only HTTP proxy to the Python market-data service.
/// Propagates the authenticated organization id for tenant scoping/audit; never
/// forwards bearer tokens or upstream provider API keys.
/// </summary>
public sealed class LiveMarketDataProxy : ILiveMarketDataProxy
{
    private readonly HttpClient _http;
    private readonly ILogger<LiveMarketDataProxy> _logger;

    public LiveMarketDataProxy(HttpClient http, IOptions<MarketDataServiceOptions> options, ILogger<LiveMarketDataProxy> logger)
    {
        _http = http;
        _logger = logger;
        _http.Timeout = TimeSpan.FromSeconds(Math.Max(1, options.Value.TimeoutSeconds));
    }

    public async Task<JsonElement?> GetAsync(string path, Guid organizationId, CancellationToken cancellationToken, params (string Key, string Value)[] query)
    {
        var relative = path.TrimStart('/');
        var queryString = string.Join("&", query
            .Where(q => !string.IsNullOrWhiteSpace(q.Value))
            .Select(q => $"{Uri.EscapeDataString(q.Key)}={Uri.EscapeDataString(q.Value)}"));
        var url = queryString.Length > 0 ? $"{relative}?{queryString}" : relative;

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.TryAddWithoutValidation("X-Client", "portfolio-risk-api");
        request.Headers.TryAddWithoutValidation("X-Organization-Id", organizationId.ToString());
        try
        {
            using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Market-data service returned {StatusCode} for {Path}", (int)response.StatusCode, relative);
                return null;
            }
            using var document = JsonDocument.Parse(body);
            return document.RootElement.Clone();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            _logger.LogWarning(ex, "Market-data service unavailable for {Path}", relative);
            return null;
        }
    }
}
