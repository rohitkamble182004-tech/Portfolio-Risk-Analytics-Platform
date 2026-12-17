namespace PortfolioRisk.Domain.Identity;

public sealed class RolePermission
{
    private RolePermission()
    {
    }

    public RolePermission(Guid roleId, Guid permissionId)
    {
        if (roleId == Guid.Empty) throw new DomainValidationException("RoleId is required.");
        if (permissionId == Guid.Empty) throw new DomainValidationException("PermissionId is required.");
        RoleId = roleId;
        PermissionId = permissionId;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid RoleId { get; private set; }
    public Guid PermissionId { get; private set; }

    public Role? Role { get; private set; }
    public Permission? Permission { get; private set; }
}
