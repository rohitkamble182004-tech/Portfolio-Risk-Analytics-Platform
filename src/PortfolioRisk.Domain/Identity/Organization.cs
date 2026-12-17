namespace PortfolioRisk.Domain.Identity;

public sealed class Organization
{
    public const int NameMaxLength = 128;
    public const int SlugMaxLength = 128;

    private Organization()
    {
    }

    public Organization(Guid id, string name, string slug, bool isActive, DateTimeOffset createdAtUtc)
    {
        if (id == Guid.Empty) throw new DomainValidationException("Organization id is required.");
        Id = id;
        Name = Required(name, nameof(name), NameMaxLength);
        Slug = Required(slug, nameof(slug), SlugMaxLength);
        IsActive = isActive;
        CreatedAtUtc = createdAtUtc.ToUniversalTime();
        UpdatedAtUtc = CreatedAtUtc;
    }

    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Slug { get; private set; } = string.Empty;
    public bool IsActive { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }
    public uint RowVersion { get; private set; }

    public ICollection<OrganizationMember> Members { get; private set; } = [];
    public ICollection<UserRole> UserRoles { get; private set; } = [];

    public void Rename(string name, DateTimeOffset updatedAtUtc)
    {
        Name = Required(name, nameof(name), NameMaxLength);
        UpdatedAtUtc = updatedAtUtc.ToUniversalTime();
    }

    private static string Required(string value, string name, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value)) throw new DomainValidationException($"{name} is required.");
        var trimmed = value.Trim();
        if (trimmed.Length > maxLength) throw new DomainValidationException($"{name} cannot exceed {maxLength} characters.");
        return trimmed;
    }
}
