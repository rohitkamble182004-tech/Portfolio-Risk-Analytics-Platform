using System.Security.Claims;
using PortfolioRisk.Application.Abstractions;

namespace PortfolioRisk.Worker.AsyncProcessing;

public sealed class FixedTenantContext(Guid organizationId) : ITenantContext
{
    public Guid? OrganizationId { get; } = organizationId;
    public bool HasTenant => OrganizationId.HasValue;
    public bool IsSystemContext => false;
    public string? SystemContextReason => null;
    public Guid? SystemActorUserId => null;
    public IDisposable BeginSystemContext(string reason, Guid? actorUserId = null) => throw new NotSupportedException("Trusted worker context cannot enter system context.");
}

public sealed class FixedCurrentUser(Guid userId, Guid organizationId) : ICurrentUser
{
    public bool IsAuthenticated => true; // verified persisted command + active membership rechecked separately; no JWT
    public Guid? UserId { get; } = userId;
    public Guid? OrganizationId { get; } = organizationId;
    public string? Email => null;
    public string? SecurityStamp => null;
    public Guid? SessionId => null;
    public IReadOnlyCollection<string> Roles { get; } = []; // no client/persisted HTTP roles; IPermissionService checks persisted permission
    public IReadOnlyCollection<string> Permissions { get; } = []; // no client-controlled permission; IPermissionService rechecks persisted permission
    public ClaimsPrincipal Principal { get; } = new(); // no JWT or HTTP claims forwarded
}
