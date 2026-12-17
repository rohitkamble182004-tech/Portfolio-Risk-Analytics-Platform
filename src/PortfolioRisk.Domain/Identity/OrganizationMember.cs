namespace PortfolioRisk.Domain.Identity;

public sealed class OrganizationMember
{
    private OrganizationMember()
    {
    }

    public OrganizationMember(Guid organizationId, Guid userId, DateTimeOffset joinedAtUtc, bool isActive = true)
    {
        if (organizationId == Guid.Empty) throw new DomainValidationException("OrganizationId is required.");
        if (userId == Guid.Empty) throw new DomainValidationException("UserId is required.");
        OrganizationId = organizationId;
        UserId = userId;
        JoinedAtUtc = joinedAtUtc.ToUniversalTime();
        IsActive = isActive;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OrganizationId { get; private set; }
    public Guid UserId { get; private set; }
    public DateTimeOffset JoinedAtUtc { get; private set; }
    public bool IsActive { get; private set; }
    public uint RowVersion { get; private set; }

    public Organization? Organization { get; private set; }
    public User? User { get; private set; }
}
