using System.Globalization;
using System.Text.RegularExpressions;
using System.Text.Json;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PortfolioRisk.Api.Clients;
using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Infrastructure.MarketData.Candles;

namespace PortfolioRisk.Api.Controllers;

/// <summary>
/// Phase 1 market-data endpoints proxying the Python provider service.
/// Authenticated and tenant-scoped; no live streaming, no fabricated series.
/// </summary>
[ApiController]
[ApiVersionNeutral]
[Route("api/market")]
[Authorize]
public sealed class LiveMarketController(ILiveMarketDataProxy proxy, ICurrentUser currentUser) : ControllerBase
{
    private static readonly Regex ValidSymbol = new("^[A-Z0-9][A-Z0-9._-]{0,31}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly string[] AllowedIntervals = ["1m", "5m", "15m", "30m", "1h", "4h", "1d", "1w"];
    private static readonly string[] AllowedRanges = ["1d", "1w", "1m", "1mo", "3m", "3mo", "6m", "6mo", "1y", "5y"];

    [HttpGet("symbols")]
    public async Task<IActionResult> Symbols([FromQuery] string? q, CancellationToken cancellationToken)
    {
        if (!TryGetOrganizationId(out var orgId)) return Unauthorized();
        var query = (q ?? string.Empty).Trim();
        if (query.Length == 0 || query.Length > 64) return BadRequest(new { error = "query_required", status = "unavailable" });

        var payload = await proxy.GetAsync("symbols", orgId, cancellationToken, ("q", query));
        if (payload is null) return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "market_data_service_unavailable", status = "unavailable", delayed = true });
        return Ok(payload.Value);
    }

    [HttpGet("quote/{symbol}")]
    public async Task<IActionResult> Quote([FromRoute] string symbol, CancellationToken cancellationToken)
    {
        if (!TryGetOrganizationId(out var orgId)) return Unauthorized();
        if (!ValidSymbol.IsMatch((symbol ?? string.Empty).Trim().ToUpperInvariant()))
            return BadRequest(new { error = "invalid_symbol", status = "unavailable" });

        var normalized = (symbol ?? string.Empty).Trim().ToUpperInvariant();
        var payload = await proxy.GetAsync($"quote/{Uri.EscapeDataString(normalized)}", orgId, cancellationToken);
        if (payload is null) return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "market_data_service_unavailable", status = "unavailable", delayed = true });
        return Ok(payload.Value);
    }

    [HttpGet("history/{symbol}")]
    public async Task<IActionResult> History(
        [FromRoute] string symbol,
        [FromQuery] string? interval,
        [FromQuery] string? range,
        [FromQuery] string? start,
        [FromQuery] string? end,
        [FromQuery] string? provider,
        CancellationToken cancellationToken)
    {
        if (!TryGetOrganizationId(out var orgId)) return Unauthorized();
        var normalizedSymbol = (symbol ?? string.Empty).Trim().ToUpperInvariant();
        if (!ValidSymbol.IsMatch(normalizedSymbol))
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["symbol"] = [$"Symbol '{symbol}' is invalid."]
            }) { Title = "Invalid market history request.", Status = StatusCodes.Status400BadRequest });

        var intervalValue = string.IsNullOrWhiteSpace(interval) ? "1d" : interval.Trim().ToLowerInvariant();
        if (!AllowedIntervals.Contains(intervalValue, StringComparer.Ordinal))
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["interval"] = [$"Interval '{intervalValue}' is not supported."]
            }) { Title = "Invalid market history request.", Status = StatusCodes.Status400BadRequest });

        var rangeValue = string.IsNullOrWhiteSpace(range) ? null : range.Trim().ToLowerInvariant();
        if (rangeValue is not null && !AllowedRanges.Contains(rangeValue, StringComparer.Ordinal))
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["range"] = [$"Range '{rangeValue}' is not supported."]
            }) { Title = "Invalid market history request.", Status = StatusCodes.Status400BadRequest });

        var normalized = normalizedSymbol;
        var payload = await proxy.GetAsync(
            $"history/{Uri.EscapeDataString(normalized)}",
            orgId,
            cancellationToken,
            ("interval", intervalValue),
            ("range", rangeValue ?? string.Empty),
            ("start", start ?? string.Empty),
            ("end", end ?? string.Empty),
            ("provider", provider ?? string.Empty));
        if (payload is null) return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "market_data_service_unavailable", status = "unavailable", delayed = true });

        var root = payload.Value;
        var status = ReadString(root, "status") ?? "unavailable";
        var reason = ReadString(root, "reason");
        var upstreamOk = string.Equals(status, "ok", StringComparison.OrdinalIgnoreCase);
        // Apply the existing candle-quality rules only to alleged "ok" series;
        // preserve explicit upstream statuses (premium_required, rate_limited, ...).
        var qualityResult = upstreamOk ? EvaluateQuality(root) : new CandleSeriesQuality.Result(true, reason);
        if (!upstreamOk || qualityResult.IsDegraded)
        {
            var effectiveStatus = upstreamOk ? "insufficient_data" : status;
            var rejectionReason = upstreamOk ? qualityResult.Reason : reason;
            var httpStatus = effectiveStatus is "insufficient_data" or "invalid_window" or "unsupported_interval"
                ? StatusCodes.Status422UnprocessableEntity
                : StatusCodes.Status503ServiceUnavailable;
            return StatusCode(httpStatus, new
            {
                status = effectiveStatus,
                reason = rejectionReason,
                quality = new { isDegraded = true, reason = rejectionReason },
                delayed = true,
                candles = Array.Empty<object>(),
                attempts = GetProperty(root, "attempts")
            });
        }

        // Rebuild a clean response: never pass through degraded/flat candles as Ok.
        return Ok(new
        {
            symbol = ReadString(root, "symbol") ?? normalized,
            interval = ReadString(root, "interval") ?? intervalValue,
            range = ReadString(root, "range"),
            status = "ok",
            source = ReadString(root, "source"),
            provider = ReadString(root, "provider"),
            delayed = true,
            quality = GetProperty(root, "quality"),
            candles = GetProperty(root, "candles"),
            attempts = GetProperty(root, "attempts")
        });
    }

    [HttpGet("providers")]
    public async Task<IActionResult> Providers(CancellationToken cancellationToken)
    {
        if (!TryGetOrganizationId(out var orgId)) return Unauthorized();
        var payload = await proxy.GetAsync("providers", orgId, cancellationToken);
        if (payload is null) return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "market_data_service_unavailable", status = "unavailable", delayed = true });
        return Ok(payload.Value);
    }

    private bool TryGetOrganizationId(out Guid organizationId)
    {
        if (currentUser.IsAuthenticated && currentUser.OrganizationId is { } org)
        {
            organizationId = org;
            return true;
        }
        organizationId = Guid.Empty;
        return false;
    }

    private static JsonElement? GetProperty(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : null;

    private static string? ReadString(JsonElement element, string name)
    {
        var value = GetProperty(element, name);
        return value is { ValueKind: JsonValueKind.String } ? value.Value.GetString() : null;
    }

    /// <summary>
    /// Defense-in-depth application of the existing EOD candle-quality rules to historical OHLCV.
    /// </summary>
    private static CandleSeriesQuality.Result EvaluateQuality(JsonElement root)
    {
        var candles = GetProperty(root, "candles");
        if (candles is not { ValueKind: JsonValueKind.Array } || candles.Value.GetArrayLength() == 0)
            return new CandleSeriesQuality.Result(true, "insufficient_bars:0<20");

        var points = new List<(string TimestampUtc, decimal Close)>();
        foreach (var item in candles.Value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            var t = ReadString(item, "t");
            if (!DateTimeOffset.TryParse(t, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var ts))
                return new CandleSeriesQuality.Result(true, "invalid_timestamp");
            if (!TryDecimal(item, "o", out _) || !TryDecimal(item, "h", out _)
                || !TryDecimal(item, "l", out _) || !TryDecimal(item, "c", out var c))
                return new CandleSeriesQuality.Result(true, "invalid_ohlc");
            points.Add((ts.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture), c));
        }
        return CandleSeriesQuality.Evaluate(points);
    }

    private static bool TryDecimal(JsonElement element, string name, out decimal value)
    {
        value = default;
        var prop = GetProperty(element, name);
        return prop is { ValueKind: JsonValueKind.Number } && prop.Value.TryGetDecimal(out value);
    }
}
