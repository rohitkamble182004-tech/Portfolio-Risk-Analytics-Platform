using PortfolioRisk.Domain.Identity;

namespace PortfolioRisk.Application.Abstractions;

public interface IAuditStore
{
    Task WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default);
}

public static class AuditActions
{
    public const string UserRegistered = "user.registered";
    public const string UserLoginSucceeded = "user.login.succeeded";
    public const string UserLoginFailed = "user.login.failed";
    public const string UserRefreshSucceeded = "user.refresh.succeeded";
    public const string UserRefreshReuseDetected = "user.refresh.reuse_detected";
    public const string UserLogout = "user.logout";
    public const string UserLogoutAll = "user.logout_all";
    public const string OrganizationCreated = "organization.created";
    public const string OrganizationMemberAdded = "organization.member.added";
    public const string OrganizationMemberRemoved = "organization.member.removed";
    public const string InviteCreated = "invite.created";
    public const string InviteRevoked = "invite.revoked";
    public const string InviteAccepted = "invite.accepted";
    public const string RoleAssigned = "role.assigned";
    public const string RoleRevoked = "role.revoked";
    public const string PermissionChanged = "permission.changed";
    public const string SecurityPolicyChanged = "security.policy.changed";
}
