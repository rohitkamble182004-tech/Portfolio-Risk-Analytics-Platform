using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace PortfolioRisk.Api.Clients;

/// <summary>
/// Calls the Python market-data service ref-counted /subscriptions endpoint on behalf
/// of authenticated users. N browsers watching the same symbol => 1 upstream feed.
/// Never forwards bearer tokens or provider keys; tenant id is sent for audit only.
/// </summary>
public interface ILiveMarketSubscriptionClient
{
    Task<bool> SubscribeAsync(string symbol, Guid organizationId, CancellationToken cancellationToken = default);
    Task<bool> UnsubscribeAsync(string symbol, Guid organizationId, CancellationToken cancellationToken = default);
}

public sealed class LiveMarketSubscriptionClient(
    HttpClient http,
    ILogger<LiveMarketSubscriptionClient> logger) : ILiveMarketSubscriptionClient
{
    private static readonly JsonSerializerOptions Serializer = new(JsonSerializerDefaults.Web);

    public async Task<bool> SubscribeAsync(string symbol, Guid organizationId, CancellationToken cancellationToken = default) =>
        await SendAsync(HttpMethod.Post, symbol, organizationId, cancellationToken).ConfigureAwait(false);

    public async Task<bool> UnsubscribeAsync(string symbol, Guid organizationId, CancellationToken cancellationToken = default) =>
        await SendAsync(HttpMethod.Delete, symbol, organizationId, cancellationToken).ConfigureAwait(false);

    private async Task<bool> SendAsync(HttpMethod method, string symbol, Guid organizationId, CancellationToken cancellationToken)
    {
        var body = JsonSerializer.Serialize(new { symbols = new[] { symbol }, provider = "finnhub" }, Serializer);
        using var request = new HttpRequestMessage(method, "subscriptions")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.TryAddWithoutValidation("X-Client", "portfolio-risk-api");
        request.Headers.TryAddWithoutValidation("X-Organization-Id", organizationId.ToString());
        try
        {
            using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Market-data subscription {Method} failed with {StatusCode} for {Symbol}",
                    method, (int)response.StatusCode, symbol);
                return false;
            }
            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning(ex, "Market-data subscription service unavailable for {Symbol}", symbol);
            return false;
        }
    }
}
