using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Application.PortfolioManagement;

namespace PortfolioRisk.Api.Hubs;

/// <summary>
/// Authenticated, tenant-scoped hub for live portfolio valuation updates.
/// Group name: portfolio:{portfolioId}. Join requires portfolio ownership in the caller's org.
/// </summary>
[Authorize]
public sealed class PortfolioHub(
    ICurrentUser currentUser,
    IServiceScopeFactory scopeFactory,
    ILogger<PortfolioHub> logger) : Hub
{
    public async Task<object> SubscribePortfolio(Guid portfolioId)
    {
        var (userId, orgId) = ResolveIdentity();
        await EnsureOwnedAsync(portfolioId, orgId, Context.ConnectionAborted).ConfigureAwait(false);
        var group = GroupName(portfolioId);
        await Groups.AddToGroupAsync(Context.ConnectionId, group, Context.ConnectionAborted).ConfigureAwait(false);
        logger.LogInformation("PortfolioHub subscribe user={UserId} org={OrgId} portfolio={PortfolioId}", userId, orgId, portfolioId);
        return new { group, portfolioId, subscribed = true };
    }

    public async Task<object> UnsubscribePortfolio(Guid portfolioId)
    {
        var (userId, _) = ResolveIdentity();
        var group = GroupName(portfolioId);
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, group, Context.ConnectionAborted).ConfigureAwait(false);
        logger.LogInformation("PortfolioHub unsubscribe user={UserId} portfolio={PortfolioId}", userId, portfolioId);
        return new { group, portfolioId, subscribed = false };
    }

    public static string GroupName(Guid portfolioId) => $"portfolio:{portfolioId:D}";

    private async Task EnsureOwnedAsync(Guid portfolioId, Guid orgId, CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IPortfolioRepository>();
        var portfolio = await repo.FindAsync(portfolioId, orgId, cancellationToken).ConfigureAwait(false);
        if (portfolio is null) throw new HubException("portfolio_not_found");
    }

    private (Guid UserId, Guid OrganizationId) ResolveIdentity()
    {
        var principal = currentUser.IsAuthenticated ? currentUser.Principal : Context.User;
        var userId = currentUser.UserId ?? ReadGuid(principal, "sub") ?? ReadGuid(principal, System.Security.Claims.ClaimTypes.NameIdentifier);
        var orgId = currentUser.OrganizationId ?? ReadGuid(principal, "organization_id") ?? ReadGuid(principal, "org_id") ?? ReadGuid(principal, "tenant_id");
        if (principal?.Identity?.IsAuthenticated == true && userId is not null && orgId is not null)
            return (userId.Value, orgId.Value);
        throw new HubException("unauthorized");
    }

    private static Guid? ReadGuid(System.Security.Claims.ClaimsPrincipal? principal, string claimType)
    {
        var value = principal?.FindFirst(claimType)?.Value;
        return Guid.TryParse(value, out var id) ? id : null;
    }
}
