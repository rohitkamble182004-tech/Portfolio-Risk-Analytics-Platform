using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using PortfolioRisk.Api.Valuation;

namespace PortfolioRisk.Api.Hubs;

public enum MarketEventKind
{
    CandleUpdate,
    CandleClose,
    Tick,
}

/// <summary>
/// Group-addressed fan-out from the Redis relay to SignalR clients.
/// Payloads are forwarded verbatim (source + delayedFlag/delayed_flag untouched).
/// </summary>
public interface IMarketEventSink
{
    Task SendAsync(MarketEventKind kind, string symbol, string? interval, JsonElement payload, CancellationToken cancellationToken = default);
}

public sealed class MarketHubEventSink(IHubContext<MarketHub> hub, IMarketPriceObserver? priceObserver = null) : IMarketEventSink
{
    public async Task SendAsync(MarketEventKind kind, string symbol, string? interval, JsonElement payload, CancellationToken cancellationToken = default)
    {
        var group = kind == MarketEventKind.Tick ? $"{symbol}:tick" : $"{symbol}:{interval}";
        var method = kind switch
        {
            MarketEventKind.CandleUpdate => "candleUpdate",
            MarketEventKind.CandleClose => "candleClose",
            _ => "tick",
        };
        // JsonElement preserves verbatim JSON payload fields (source, delayedFlag, delayed_flag, ...).
        await hub.Clients.Group(group).SendAsync(method, payload, cancellationToken).ConfigureAwait(false);

        if (priceObserver is not null && TryExtractPrice(kind, payload, out var price, out var asOfUtc, out var source, out var delayed, out var quoteAsset))
        {
            await priceObserver.OnMarketPriceAsync(symbol, price, asOfUtc, source, delayed, quoteAsset, cancellationToken).ConfigureAwait(false);
        }
    }

    public static bool TryExtractPrice(MarketEventKind kind, JsonElement payload, out decimal price, out DateTimeOffset asOfUtc, out string source, out bool delayed, out string? quoteAsset)
    {
        price = 0m;
        asOfUtc = DateTimeOffset.UtcNow;
        source = "unknown";
        delayed = true;
        quoteAsset = null;
        try
        {
            if (kind is MarketEventKind.CandleClose or MarketEventKind.CandleUpdate
                && payload.TryGetProperty("candle", out var candle))
            {
                if (!TryReadDecimal(candle, "c", out price) && !TryReadDecimal(candle, "close", out price)) return false;
                source = ReadString(candle, "source") ?? "unknown";
                delayed = ReadBool(candle, "delayedFlag") ?? ReadBool(candle, "delayed_flag") ?? true;
                quoteAsset = ReadString(candle, "quoteAsset") ?? ReadString(candle, "quote_asset");
                // Candle: use last-update time, never bucket open time.
                var ts = ReadTime(candle, allowBucketTime: false);
                if (ts is null) return false;
                asOfUtc = ts.Value;
                return price > 0;
            }

            if (kind == MarketEventKind.Tick)
            {
                if (!TryReadDecimal(payload, "price", out price)) return false;
                source = ReadString(payload, "source") ?? "unknown";
                delayed = ReadBool(payload, "delayed_flag") ?? ReadBool(payload, "delayedFlag") ?? true;
                quoteAsset = ReadString(payload, "quoteAsset") ?? ReadString(payload, "quote_asset");
                var ts = ReadTime(payload, allowBucketTime: false);
                if (ts is null) return false;
                asOfUtc = ts.Value;
                return price > 0;
            }
        }
        catch (Exception)
        {
            return false;
        }
        return false;
    }

    private static bool TryReadDecimal(JsonElement obj, string name, out decimal value)
    {
        value = 0m;
        if (!obj.TryGetProperty(name, out var prop)) return false;
        if (prop.ValueKind == JsonValueKind.Number && prop.TryGetDecimal(out value)) return true;
        return prop.ValueKind == JsonValueKind.String && decimal.TryParse(prop.GetString(), out value);
    }

    private static string? ReadString(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String ? prop.GetString() : null;

    private static bool? ReadBool(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out var prop)) return null;
        return prop.ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => null };
    }

    private static DateTimeOffset? ReadTime(JsonElement obj, bool allowBucketTime)
    {
        // Prefer explicit event/update timestamps over bucket-open time.
        string[] names = allowBucketTime
            ? new[] { "lastUpdateUtc", "last_update_utc", "ts_utc_ms", "tsUtcMs", "ts", "timestamp", "t" }
            : new[] { "lastUpdateUtc", "last_update_utc", "ts_utc_ms", "tsUtcMs", "ts", "timestamp" };
        foreach (var name in names)
        {
            if (!obj.TryGetProperty(name, out var prop)) continue;
            if (prop.ValueKind == JsonValueKind.String && DateTimeOffset.TryParse(prop.GetString(), out var dto)) return dto.ToUniversalTime();
            if (prop.ValueKind == JsonValueKind.Number && prop.TryGetInt64(out var ms))
                return (ms > 10_000_000_000 ? DateTimeOffset.FromUnixTimeMilliseconds(ms) : DateTimeOffset.FromUnixTimeSeconds(ms)).ToUniversalTime();
        }
        return null;
    }
}

/// <summary>Parses Phase 2/3 Redis pub/sub channels into group-addressed market events.</summary>
public static class MarketChannelParser
{
    public static bool TryParse(string channel, out MarketEventKind kind, out string symbol, out string? interval)
    {
        kind = default;
        symbol = string.Empty;
        interval = null;
        if (string.IsNullOrWhiteSpace(channel)) return false;

        if (channel.StartsWith("market:candle:live:", StringComparison.Ordinal))
        {
            var parts = channel["market:candle:live:".Length..].Split(':');
            if (parts.Length == 2 && IsSymbol(parts[0]) && IsInterval(parts[1]))
            {
                kind = MarketEventKind.CandleUpdate;
                symbol = parts[0].ToUpperInvariant();
                interval = parts[1].ToLowerInvariant();
                return true;
            }
            return false;
        }

        if (channel.StartsWith("market:candle:", StringComparison.Ordinal))
        {
            var parts = channel["market:candle:".Length..].Split(':');
            if (parts.Length == 2 && IsSymbol(parts[0]) && IsInterval(parts[1]))
            {
                kind = MarketEventKind.CandleClose;
                symbol = parts[0].ToUpperInvariant();
                interval = parts[1].ToLowerInvariant();
                return true;
            }
            return false;
        }

        if (channel.StartsWith("market:tick:", StringComparison.Ordinal))
        {
            var raw = channel["market:tick:".Length..];
            if (raw != "all" && IsSymbol(raw))
            {
                kind = MarketEventKind.Tick;
                symbol = raw.ToUpperInvariant();
                return true;
            }
        }
        return false;
    }

    private static bool IsSymbol(string value) =>
        !string.IsNullOrEmpty(value) && value.Length <= 32 && value.All(c => char.IsLetterOrDigit(c) || c is '.' or '_' or '-');

    private static bool IsInterval(string value) =>
        value is "1m" or "5m" or "15m" or "30m" or "1h" or "4h" or "1d" or "1w";
}
