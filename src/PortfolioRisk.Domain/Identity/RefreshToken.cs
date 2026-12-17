namespace PortfolioRisk.Domain.Identity;

public sealed class RefreshToken
{
    private RefreshToken()
    {
    }

    public RefreshToken(
        Guid id,
        Guid userId,
        Guid organizationId,
        string tokenHash,
        Guid tokenFamilyId,
        DateTimeOffset expiresAtUtc,
        DateTimeOffset createdAtUtc,
        string? createdByIpAddress = null,
        string? userAgent = null)
    {
        if (id == Guid.Empty) throw new DomainValidationException("Refresh token id is required.");
        if (userId == Guid.Empty) throw new DomainValidationException("UserId is required.");
        if (organizationId == Guid.Empty) throw new DomainValidationException("OrganizationId is required.");
        if (string.IsNullOrWhiteSpace(tokenHash)) throw new DomainValidationException("TokenHash is required.");
        if (tokenFamilyId == Guid.Empty) throw new DomainValidationException("TokenFamilyId is required.");
        Id = id;
        UserId = userId;
        OrganizationId = organizationId;
        TokenHash = tokenHash;
        TokenFamilyId = tokenFamilyId;
        ExpiresAtUtc = expiresAtUtc.ToUniversalTime();
        CreatedAtUtc = createdAtUtc.ToUniversalTime();
        CreatedByIpAddress = createdByIpAddress;
        UserAgent = userAgent;
    }

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public Guid OrganizationId { get; private set; }
    public string TokenHash { get; private set; } = string.Empty;
    public Guid TokenFamilyId { get; private set; }
    public DateTimeOffset ExpiresAtUtc { get; private set; }
    public DateTimeOffset? RevokedAtUtc { get; private set; }
    public Guid? ReplacedByTokenId { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public string? CreatedByIpAddress { get; private set; }
    public string? UserAgent { get; private set; }
    public uint RowVersion { get; private set; }

    public User? User { get; private set; }
    public Organization? Organization { get; private set; }

    public bool IsRevoked => RevokedAtUtc.HasValue;
    public bool IsExpired(DateTimeOffset now) => ExpiresAtUtc <= now.ToUniversalTime();
    public bool WasRotatedOrRevoked => RevokedAtUtc.HasValue || ReplacedByTokenId.HasValue;
    public bool IsActive(DateTimeOffset now) => !WasRotatedOrRevoked && !IsExpired(now);

    public void MarkReplaced(Guid replacementTokenId, DateTimeOffset revokedAtUtc)
    {
        if (replacementTokenId == Guid.Empty) throw new DomainValidationException("Replacement token id is required.");
        ReplacedByTokenId = replacementTokenId;
        RevokedAtUtc ??= revokedAtUtc.ToUniversalTime();
    }

    public void Revoke(DateTimeOffset revokedAtUtc) => RevokedAtUtc ??= revokedAtUtc.ToUniversalTime();

    public void RequireReuseDetection() => Revoke(DateTimeOffset.UtcNow);
}
