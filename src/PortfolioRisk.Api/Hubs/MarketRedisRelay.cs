using System.Text.Json;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace PortfolioRisk.Api.Hubs;

public sealed class MarketHubOptions
{
    public const string SectionName = "MarketHub";
    public string? RedisUrl { get; set; }
    public int MaxConnectionsPerUser { get; set; } = 4;
    public bool Enabled { get; set; } = true;
}

/// <summary>
/// Subscribes to Python-published Redis pub/sub channels and relays verbatim payloads
/// to SignalR groups. No Redis URL => no fabricated events; relay stays down.
/// </summary>
public sealed class MarketRedisRelay(
    IOptions<MarketHubOptions> options,
    IMarketEventSink sink,
    ILogger<MarketRedisRelay> logger) : BackgroundService
{
    private static readonly RedisChannel CandlePattern = RedisChannel.Pattern("market:candle:*");
    private static readonly RedisChannel TickPattern = RedisChannel.Pattern("market:tick:*");

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var url = ResolveRedisUrl();
        if (!options.Value.Enabled || string.IsNullOrWhiteSpace(url))
        {
            logger.LogWarning("MarketHub Redis relay disabled reason=REDIS_URL_not_set (no fabricated events)");
            return;
        }

        try
        {
            var mux = await ConnectionMultiplexer.ConnectAsync(url).ConfigureAwait(false);
            await using var _ = mux;
            var subscriber = mux.GetSubscriber();
            await subscriber.SubscribeAsync(CandlePattern, OnMessage).ConfigureAwait(false);
            await subscriber.SubscribeAsync(TickPattern, OnMessage).ConfigureAwait(false);
            logger.LogInformation("MarketHub Redis relay connected to configured broker (channels=market:candle:*,market:tick:*)");
            await Task.Delay(Timeout.Infinite, stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // graceful shutdown
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "MarketHub Redis relay unavailable; no events will be relayed (fabricated=false)");
        }
    }

    private string? ResolveRedisUrl()
    {
        var raw = !string.IsNullOrWhiteSpace(options.Value.RedisUrl) ? options.Value.RedisUrl : Environment.GetEnvironmentVariable("REDIS_URL");
        if (string.IsNullOrWhiteSpace(raw)) return null;
        raw = raw.Trim();
        // Accept redis://host:port/db URLs; StackExchange.Redis expects host:port configuration.
        if (Uri.TryCreate(raw, UriKind.Absolute, out var uri) && (uri.Scheme == "redis" || uri.Scheme == "rediss"))
        {
            var hostPort = uri.IsDefaultPort ? uri.Host : $"{uri.Host}:{uri.Port}";
            return string.IsNullOrEmpty(uri.UserInfo) ? hostPort : $"{hostPort},password={uri.UserInfo.Split(':').Last()}";
        }
        return raw;
    }

    private void OnMessage(RedisChannel channel, RedisValue value)
    {
        var name = channel.ToString();
        if (!MarketChannelParser.TryParse(name, out var kind, out var symbol, out var interval)) return;
        var raw = value.ToString();
        if (string.IsNullOrWhiteSpace(raw)) return;
        try
        {
            using var doc = JsonDocument.Parse(raw);
            var payload = doc.RootElement.Clone();
            // SignalR sends are async on the Redis callback thread; observe failures so no unobserved task exception occurs.
            _ = SendSafeAsync(kind, symbol, interval, name, payload);
        }
        catch (JsonException)
        {
            logger.LogWarning("MarketHub Redis relay ignored malformed JSON on {Channel}", name);
        }
    }

    private async Task SendSafeAsync(MarketEventKind kind, string symbol, string? interval, string channel, JsonElement payload)
    {
        try
        {
            await sink.SendAsync(kind, symbol, interval, payload, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "MarketHub Redis relay failed to forward event from {Channel}", channel);
        }
    }
}
