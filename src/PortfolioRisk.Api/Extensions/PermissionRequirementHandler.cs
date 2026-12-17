using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using PortfolioRisk.Application.Authorization;

namespace PortfolioRisk.Api.Extensions;

public sealed record PermissionRequirement(string Permission) : IAuthorizationRequirement;

public sealed class PermissionRequirementHandler(IPermissionService permissionService) : AuthorizationHandler<PermissionRequirement>

{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        // Never trust role/permission/tenant claims alone: verify membership + role_permissions in persistence.
        if (context.User.Identity?.IsAuthenticated != true)
        {
            context.Fail();
            return;
        }

        var userIdValue = context.User.FindFirst("sub")?.Value ?? context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var organizationIdValue = context.User.FindFirst("organization_id")?.Value ?? context.User.FindFirst("org_id")?.Value;
        if (!Guid.TryParse(userIdValue, out var userId) || !Guid.TryParse(organizationIdValue, out var organizationId))
        {
            context.Fail();
            return;
        }

        // ASP.NET authorization handlers don't expose a CancellationToken; downstream EF checks remain cancellable.
        if (await permissionService.HasPermissionAsync(userId, organizationId, requirement.Permission))
        {
            context.Succeed(requirement);
        }
        else
        {
            context.Fail();
        }
    }
}
