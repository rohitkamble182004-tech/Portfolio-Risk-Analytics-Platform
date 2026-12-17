namespace PortfolioRisk.Domain.Identity;

public sealed class Invite
{
    private Invite()
    {
    }

    public Invite(
        Guid organizationId,
        string email,
        string role,
        string tokenHash,
        DateTimeOffset expiresAtUtc,
        Guid createdByUserId,
        DateTimeOffset createdAtUtc)
    {
        if (organizationId == Guid.Empty) throw new DomainValidationException("OrganizationId is required.");
        if (string.IsNullOrWhiteSpace(email)) throw new DomainValidationException("Email is required.");
        if (string.IsNullOrWhiteSpace(role)) throw new DomainValidationException("Role is required.");
        if (string.IsNullOrWhiteSpace(tokenHash)) throw new DomainValidationException("TokenHash is required.");
        if (createdByUserId == Guid.Empty) throw new DomainValidationException("CreatedByUserId is required.");
        if (expiresAtUtc <= DateTimeOffset.UtcNow) throw new DomainValidationException("Invite expiry must be in the future.");

        OrganizationId = organizationId;
        Email = email.Trim();
        NormalizedEmail = Email.ToUpperInvariant();
        Role = role.Trim();
        TokenHash = tokenHash;
        ExpiresAtUtc = expiresAtUtc.ToUniversalTime();
        CreatedByUserId = createdByUserId;
        CreatedAtUtc = createdAtUtc.ToUniversalTime();
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OrganizationId { get; private set; }
    public string Email { get; private set; } = string.Empty;
    public string NormalizedEmail { get; private set; } = string.Empty;
    public string Role { get; private set; } = string.Empty;
    public string TokenHash { get; private set; } = string.Empty;
    public DateTimeOffset ExpiresAtUtc { get; private set; }
    public DateTimeOffset? UsedAtUtc { get; private set; }
    public DateTimeOffset? RevokedAtUtc { get; private set; }
    public Guid CreatedByUserId { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public uint RowVersion { get; private set; }

    public Organization? Organization { get; private set; }

    public bool IsExpired(DateTimeOffset now) => ExpiresAtUtc <= now;
    public bool IsRevoked => RevokedAtUtc is not null;
    public bool IsUsed => UsedAtUtc is not null;

    public string Status(DateTimeOffset now) =>
        UsedAtUtc is not null ? "used"
        : RevokedAtUtc is not null ? "revoked"
        : IsExpired(now) ? "expired"
        : "pending";

    public void MarkUsed(DateTimeOffset usedAtUtc)
    {
        if (UsedAtUtc is not null || RevokedAtUtc is not null || IsExpired(usedAtUtc))
            throw new DomainValidationException("Invite is no longer redeemable.");
        UsedAtUtc = usedAtUtc.ToUniversalTime();
    }

    public void Revoke(DateTimeOffset revokedAtUtc)
    {
        RevokedAtUtc = (RevokedAtUtc ?? revokedAtUtc).ToUniversalTime();
    }
}
