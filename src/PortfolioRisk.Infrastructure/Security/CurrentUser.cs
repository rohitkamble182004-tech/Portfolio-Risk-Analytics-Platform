using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using PortfolioRisk.Application.Abstractions;

namespace PortfolioRisk.Infrastructure.Security;

public sealed class CurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    private ClaimsPrincipal? PrincipalFromContext => httpContextAccessor.HttpContext?.User;

    public bool IsAuthenticated => PrincipalFromContext?.Identity?.IsAuthenticated == true;
    public Guid? UserId => ReadGuid("sub") ?? ReadGuid(ClaimTypes.NameIdentifier);
    public Guid? OrganizationId => ReadGuid("organization_id") ?? ReadGuid("org_id") ?? ReadGuid("tenant_id");
    public string? Email => PrincipalFromContext?.FindFirst("email")?.Value ?? PrincipalFromContext?.FindFirst(ClaimTypes.Email)?.Value;
    public string? SecurityStamp => PrincipalFromContext?.FindFirst("security_stamp")?.Value;
    public Guid? SessionId => ReadGuid("session_id") ?? ReadGuid("sid");
    public IReadOnlyCollection<string> Roles =>
        PrincipalFromContext?.Claims
            .Where(c => c.Type == "role" || c.Type == ClaimTypes.Role)
            .Select(c => c.Value)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray() ?? [];
    public IReadOnlyCollection<string> Permissions =>
        PrincipalFromContext?.Claims.Where(c => c.Type == "permission").Select(c => c.Value).Distinct().ToArray() ?? [];
    public ClaimsPrincipal Principal => PrincipalFromContext ?? new ClaimsPrincipal();

    private Guid? ReadGuid(string claimType)
    {
        var value = PrincipalFromContext?.FindFirst(claimType)?.Value;
        return Guid.TryParse(value, out var id) ? id : null;
    }
}
