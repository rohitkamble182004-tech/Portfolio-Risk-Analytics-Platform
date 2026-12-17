using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using PortfolioRisk.Application.Authorization;

namespace PortfolioRisk.Api.Extensions;

public sealed class PermissionClaimsTransformation(IPermissionService permissionService) : IClaimsTransformation
{
    public async Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true) return principal;

        var userIdValue = principal.FindFirst("sub")?.Value ?? principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var organizationIdValue = principal.FindFirst("organization_id")?.Value ?? principal.FindFirst("org_id")?.Value;
        if (!Guid.TryParse(userIdValue, out var userId) || !Guid.TryParse(organizationIdValue, out var organizationId)) return principal;

        var claimsIdentity = principal.Identity as ClaimsIdentity ?? new ClaimsIdentity(principal.Claims, principal.Identity?.AuthenticationType);
        var existingPermissions = claimsIdentity.FindAll("permission").Select(c => c.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var existingRoles = claimsIdentity.FindAll("role").Select(c => c.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var existingRolesNameIdentifier = claimsIdentity.FindAll(ClaimTypes.Role).Select(c => c.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var permissions = await permissionService.GetPermissionsAsync(userId, organizationId);
        var roles = await permissionService.GetRolesAsync(userId, organizationId);

        foreach (var permission in permissions.Where(p => !existingPermissions.Contains(p))) claimsIdentity.AddClaim(new Claim("permission", permission));
        foreach (var role in roles.Where(r => !existingRoles.Contains(r) && !existingRolesNameIdentifier.Contains(r)))
        {
            claimsIdentity.AddClaim(new Claim("role", role));
            claimsIdentity.AddClaim(new Claim(ClaimTypes.Role, role));
        }

        return new ClaimsPrincipal(claimsIdentity);
    }
}
