namespace PortfolioRisk.Domain.Identity;

public sealed class User
{
    public const int EmailMaxLength = 256;
    public const int PasswordHashMaxLength = 512;

    private User()
    {
    }

    public User(
        Guid id,
        string email,
        string normalizedEmail,
        string passwordHash,
        bool isActive,
        bool emailConfirmed,
        DateTimeOffset createdAtUtc,
        string securityStamp)
    {
        if (id == Guid.Empty) throw new DomainValidationException("User id is required.");
        Id = id;
        Email = ValidEmail(email);
        NormalizedEmail = ValidEmail(normalizedEmail).ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(passwordHash)) throw new DomainValidationException("Password hash is required.");
        if (passwordHash.Length > PasswordHashMaxLength) throw new DomainValidationException("Password hash is too long.");
        PasswordHash = passwordHash;
        IsActive = isActive;
        EmailConfirmed = emailConfirmed;
        SecurityStamp = string.IsNullOrWhiteSpace(securityStamp) ? Guid.NewGuid().ToString("N") : securityStamp;
        CreatedAtUtc = createdAtUtc.ToUniversalTime();
        UpdatedAtUtc = CreatedAtUtc;
    }

    public Guid Id { get; private set; }
    public string Email { get; private set; } = string.Empty;
    public string NormalizedEmail { get; private set; } = string.Empty;
    public string PasswordHash { get; private set; } = string.Empty;
    public string SecurityStamp { get; private set; } = string.Empty;
    public bool IsActive { get; private set; }
    public bool EmailConfirmed { get; private set; }
    public int FailedLoginAttempts { get; private set; }
    public DateTimeOffset? LockoutEndUtc { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }
    public uint RowVersion { get; private set; }

    public ICollection<OrganizationMember> OrganizationMemberships { get; private set; } = [];
    public ICollection<UserRole> UserRoles { get; private set; } = [];
    public ICollection<RefreshToken> RefreshTokens { get; private set; } = [];

    public bool IsLockedOut(DateTimeOffset now) => LockoutEndUtc.HasValue && LockoutEndUtc.Value > now.ToUniversalTime();

    public void RegisterFailedLogin(DateTimeOffset nowUtc, int maxFailedAttempts, TimeSpan lockoutDuration)
    {
        FailedLoginAttempts++;
        if (FailedLoginAttempts >= Math.Max(1, maxFailedAttempts))
        {
            LockoutEndUtc = nowUtc.ToUniversalTime().Add(lockoutDuration);
            FailedLoginAttempts = 0;
        }
        UpdatedAtUtc = nowUtc.ToUniversalTime();
    }

    public void ResetFailedLogin(DateTimeOffset nowUtc)
    {
        FailedLoginAttempts = 0;
        LockoutEndUtc = null;
        UpdatedAtUtc = nowUtc.ToUniversalTime();
    }

    public void ConfirmEmail()
    {
        EmailConfirmed = true;
        UpdatedAtUtc = DateTimeOffset.UtcNow;
    }

    public void RotateSecurityStamp(DateTimeOffset nowUtc)
    {
        SecurityStamp = Guid.NewGuid().ToString("N");
        UpdatedAtUtc = nowUtc.ToUniversalTime();
    }

    private static string ValidEmail(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) throw new DomainValidationException("Email is required.");
        var trimmed = value.Trim();
        if (trimmed.Length > EmailMaxLength) throw new DomainValidationException("Email is too long.");
        if (!trimmed.Contains('@', StringComparison.Ordinal)) throw new DomainValidationException("Email must contain '@'.");
        return trimmed;
    }

    public void SetPasswordHash(string passwordHash)
    {
        PasswordHash = passwordHash;
        UpdatedAtUtc = DateTimeOffset.UtcNow;
    }

    public bool IsDeleted { get; private set; }
    public DateTimeOffset? DeletedAtUtc { get; private set; }

    public void SoftDelete(DateTimeOffset nowUtc)
    {
        IsDeleted = true;
        DeletedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    public string? VerificationTokenHash { get; set; }
    public DateTimeOffset? VerificationTokenExpiry { get; set; }

    public string? ResetTokenHash { get; set; }
    public DateTimeOffset? ResetTokenExpiry { get; set; }
}
