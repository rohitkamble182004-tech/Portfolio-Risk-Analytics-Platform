using System.Text.Json;
using Microsoft.AspNetCore.SignalR;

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

public sealed class MarketHubEventSink(IHubContext<MarketHub> hub) : IMarketEventSink
{
    public Task SendAsync(MarketEventKind kind, string symbol, string? interval, JsonElement payload, CancellationToken cancellationToken = default)
    {
        var group = kind == MarketEventKind.Tick ? $"{symbol}:tick" : $"{symbol}:{interval}";
        var method = kind switch
        {
            MarketEventKind.CandleUpdate => "candleUpdate",
            MarketEventKind.CandleClose => "candleClose",
            _ => "tick",
        };
        // JsonElement preserves verbatim JSON payload fields (source, delayedFlag, delayed_flag, ...).
        return hub.Clients.Group(group).SendAsync(method, payload, cancellationToken);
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
