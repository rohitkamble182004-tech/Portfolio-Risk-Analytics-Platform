namespace PortfolioRisk.Domain.Identity;

public sealed class UserRole
{
    private UserRole()
    {
    }

    public UserRole(Guid userId, Guid roleId, Guid organizationId)
    {
        if (userId == Guid.Empty) throw new DomainValidationException("UserId is required.");
        if (roleId == Guid.Empty) throw new DomainValidationException("RoleId is required.");
        if (organizationId == Guid.Empty) throw new DomainValidationException("OrganizationId is required.");
        UserId = userId;
        RoleId = roleId;
        OrganizationId = organizationId;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid UserId { get; private set; }
    public Guid RoleId { get; private set; }
    public Guid OrganizationId { get; private set; }

    public User? User { get; private set; }
    public Role? Role { get; private set; }
    public Organization? Organization { get; private set; }
}
