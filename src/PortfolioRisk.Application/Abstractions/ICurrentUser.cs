using System.Security.Claims;

namespace PortfolioRisk.Application.Abstractions;

public interface ICurrentUser
{
    bool IsAuthenticated { get; }
    Guid? UserId { get; }
    Guid? OrganizationId { get; }
    string? Email { get; }
    string? SecurityStamp { get; }
    Guid? SessionId { get; }
    IReadOnlyCollection<string> Roles { get; }
    IReadOnlyCollection<string> Permissions { get; }
    ClaimsPrincipal Principal { get; }
}

public interface ICurrentTenant
{
    Guid OrganizationId { get; }
    bool HasTenant { get; }
    bool IsSystemContext { get; }
    Guid? OrganizationIdOrNull { get; }
}

public interface ITenantContext
{
    Guid? OrganizationId { get; }
    bool HasTenant { get; }
    bool IsSystemContext { get; }
    string? SystemContextReason { get; }
    Guid? SystemActorUserId { get; }
    IDisposable BeginSystemContext(string reason, Guid? actorUserId = null);
}
