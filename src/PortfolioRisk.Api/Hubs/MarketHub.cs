using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using PortfolioRisk.Api.Clients;
using PortfolioRisk.Application.Abstractions;

namespace PortfolioRisk.Api.Hubs;

/// <summary>
/// Authenticated, tenant-scoped SignalR relay for Phase 4 live market terminal.
/// Groups are keyed by "{SYMBOL}:{INTERVAL}". Delayed provenance is forwarded
/// verbatim from the Python candle/tick events and is never relabeled live.
/// </summary>
[Authorize]
public sealed class MarketHub(
    ICurrentUser currentUser,
    ILiveMarketSubscriptionClient subscriptions,
    MarketHubConnectionLimiter limiter,
    ILogger<MarketHub> logger) : Hub
{
    private static readonly Regex ValidSymbol = new("^[A-Z0-9][A-Z0-9._-]{0,31}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly string[] AllowedIntervals = ["1m", "5m", "15m", "30m", "1h", "4h", "1d", "1w"];

    public override async Task OnConnectedAsync()
    {
        var (userId, organizationId) = ResolveIdentity();
        if (!limiter.TryAddConnection(userId, Context.ConnectionId))
            throw new HubException("connection_limit_exceeded");

        await Clients.Caller.SendAsync("connectionStatus", new
        {
            status = "connected",
            maxConnectionsPerUser = limiter.MaxConnectionsPerUser,
        }, Context.ConnectionAborted).ConfigureAwait(false);
        logger.LogInformation("MarketHub connected user={UserId} organization={OrganizationId} connections={Count}",
            userId, organizationId, limiter.ConnectionCount(userId));
        await base.OnConnectedAsync().ConfigureAwait(false);
    }

    public async Task<object> Subscribe(string symbol, string interval)
    {
        var (userId, organizationId) = ResolveIdentity();
        if (!TryNormalize(symbol, interval, out var normalized, out var normalizedInterval))
            throw new HubException("invalid_subscription");

        // Enforce limit even if a transport invoked a hub method without OnConnectedAsync.
        if (!limiter.TryAddConnection(userId, Context.ConnectionId))
            throw new HubException("connection_limit_exceeded");

        var group = $"{normalized}:{normalizedInterval}";
        await Groups.AddToGroupAsync(Context.ConnectionId, group, Context.ConnectionAborted).ConfigureAwait(false);

        var ok = false;
        if (limiter.TryAddWatch(Context.ConnectionId, normalized, normalizedInterval))
        {
            ok = await subscriptions.SubscribeAsync(normalized, organizationId, Context.ConnectionAborted).ConfigureAwait(false);
            if (!ok)
            {
                // No refcount was acquired upstream; drop the local watch to avoid over-releasing on disconnect.
                limiter.TryRemoveWatch(Context.ConnectionId, normalized, normalizedInterval);
                await Clients.Caller.SendAsync("streamStatus", new
                {
                    status = "down",
                    reason = "upstream_subscription_failed",
                    symbol = normalized,
                    delayed = true,
                }, Context.ConnectionAborted).ConfigureAwait(false);
            }
        }
        else
        {
            // Idempotent re-subscribe for a watch already held by this connection.
            ok = true;
        }

        logger.LogInformation("MarketHub subscribe user={UserId} symbol={Symbol} interval={Interval} upstream={Ok}",
            userId, normalized, normalizedInterval, ok);
        return new { group, symbol = normalized, interval = normalizedInterval, subscribed = ok, delayed = true };
    }

    public async Task<object> Unsubscribe(string symbol, string interval)
    {
        var (userId, organizationId) = ResolveIdentity();
        if (!TryNormalize(symbol, interval, out var normalized, out var normalizedInterval))
            throw new HubException("invalid_subscription");

        var group = $"{normalized}:{normalizedInterval}";
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, group, Context.ConnectionAborted).ConfigureAwait(false);

        if (limiter.TryRemoveWatch(Context.ConnectionId, normalized, normalizedInterval))
            await subscriptions.UnsubscribeAsync(normalized, organizationId, Context.ConnectionAborted).ConfigureAwait(false);

        logger.LogInformation("MarketHub unsubscribe user={UserId} symbol={Symbol} interval={Interval}",
            userId, normalized, normalizedInterval);
        return new { group, symbol = normalized, interval = normalizedInterval, subscribed = false };
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var organizationId = TryResolveIdentity(out var identity) ? identity.OrganizationId : Guid.Empty;
        var symbols = limiter.RemoveConnection(Context.ConnectionId);
        foreach (var symbol in symbols)
        {
            try
            {
                await subscriptions.UnsubscribeAsync(symbol, organizationId, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "MarketHub disconnect unsubscribe failed for {Symbol}", symbol);
            }
        }
        await base.OnDisconnectedAsync(exception).ConfigureAwait(false);
    }

    private bool TryNormalize(string? symbol, string? interval, out string normalized, out string normalizedInterval)
    {
        normalized = (symbol ?? string.Empty).Trim().ToUpperInvariant();
        normalizedInterval = (interval ?? string.Empty).Trim().ToLowerInvariant();
        return ValidSymbol.IsMatch(normalized) && AllowedIntervals.Contains(normalizedInterval, StringComparer.Ordinal);
    }

    private (Guid UserId, Guid OrganizationId) ResolveIdentity()
    {
        if (TryResolveIdentity(out var identity)) return identity;
        throw new HubException("unauthorized");
    }

    private bool TryResolveIdentity(out (Guid UserId, Guid OrganizationId) identity)
    {
        var principal = currentUser.IsAuthenticated ? currentUser.Principal : Context.User;
        var userId = currentUser.UserId ?? ReadGuid(principal, "sub") ?? ReadGuid(principal, ClaimTypes.NameIdentifier);
        var orgId = currentUser.OrganizationId ?? ReadGuid(principal, "organization_id")
            ?? ReadGuid(principal, "org_id") ?? ReadGuid(principal, "tenant_id");
        identity = (userId ?? Guid.Empty, orgId ?? Guid.Empty);
        return principal?.Identity?.IsAuthenticated == true && userId is not null && orgId is not null;
    }

    private static Guid? ReadGuid(ClaimsPrincipal? principal, string claimType)
    {
        var value = principal?.FindFirst(claimType)?.Value;
        return Guid.TryParse(value, out var id) ? id : null;
    }
}
