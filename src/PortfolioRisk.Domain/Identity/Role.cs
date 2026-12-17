namespace PortfolioRisk.Domain.Identity;

public sealed class Role
{
    public const int NameMaxLength = 128;

    private Role()
    {
    }

    public Role(Guid id, string name, string normalizedName, string? description, bool isSystemRole, DateTimeOffset createdAtUtc)
    {
        if (id == Guid.Empty) throw new DomainValidationException("Role id is required.");
        Id = id;
        Name = Required(name, nameof(name));
        NormalizedName = Required(normalizedName, nameof(normalizedName)).ToUpperInvariant();
        Description = description?.Trim();
        IsSystemRole = isSystemRole;
        CreatedAtUtc = createdAtUtc.ToUniversalTime();
    }

    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string NormalizedName { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public bool IsSystemRole { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public uint RowVersion { get; private set; }

    public ICollection<RolePermission> RolePermissions { get; private set; } = [];
    public ICollection<UserRole> UserRoles { get; private set; } = [];

    private static string Required(string value, string name)
    {
        if (string.IsNullOrWhiteSpace(value)) throw new DomainValidationException($"{name} is required.");
        var trimmed = value.Trim();
        if (trimmed.Length > NameMaxLength) throw new DomainValidationException($"{name} cannot exceed {NameMaxLength} characters.");
        return trimmed;
    }
}
