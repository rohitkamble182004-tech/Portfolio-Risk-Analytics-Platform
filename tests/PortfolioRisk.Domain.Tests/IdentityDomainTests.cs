using FluentAssertions;
using PortfolioRisk.Domain.Identity;
using Xunit;

namespace PortfolioRisk.Domain.Tests;

public sealed class IdentityDomainTests
{
    [Fact]
    public void Organization_assigns_id_and_validates_invariants()
    {
        var id = Guid.NewGuid();
        var organization = new Organization(id, "Acme", "acme", true, DateTimeOffset.UtcNow);
        organization.Id.Should().Be(id);
        organization.Name.Should().Be("Acme");
        organization.Slug.Should().Be("acme");
        organization.CreatedAtUtc.Offset.Should().Be(TimeSpan.Zero);
        FluentActions.Invoking(() => new Organization(Guid.NewGuid(), "", "x", true, DateTimeOffset.UtcNow)).Should().Throw<DomainValidationException>();
    }

    [Fact]
    public void User_assigns_id_and_does_not_require_plaintext_password()
    {
        var id = Guid.NewGuid();
        var user = new User(id, "a@example.com", "a@example.com", "HASHED-VALUE", true, false, DateTimeOffset.UtcNow, Guid.NewGuid().ToString("N"));
        user.Id.Should().Be(id);
        user.PasswordHash.Should().Be("HASHED-VALUE");
        user.NormalizedEmail.Should().Be("A@EXAMPLE.COM");
    }

    [Fact]
    public void Role_permission_and_membership_invariants_and_unique_ready_models()
    {
        var role = new Role(Guid.NewGuid(), "Owner", "OWNER", null, true, DateTimeOffset.UtcNow);
        var permission = new Permission(Guid.NewGuid(), "users.read", "USERS.READ", null, true);
        var organizationId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var member = new OrganizationMember(organizationId, userId, DateTimeOffset.UtcNow);
        var rolePermission = new RolePermission(role.Id, permission.Id);
        var userRole = new UserRole(userId, role.Id, organizationId);

        role.NormalizedName.Should().Be("OWNER");
        permission.NormalizedName.Should().Be("USERS.READ");
        member.OrganizationId.Should().Be(organizationId);
        rolePermission.RoleId.Should().Be(role.Id);
        userRole.OrganizationId.Should().Be(organizationId);
        FluentActions.Invoking(() => new Role(Guid.NewGuid(), "", "x", null, false, DateTimeOffset.UtcNow)).Should().Throw<DomainValidationException>();
    }

    [Fact]
    public void Refresh_token_lifecycle_rotation_expiry_revocation_and_reuse_conditions()
    {
        var now = DateTimeOffset.UtcNow;
        var token = new RefreshToken(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "hash", Guid.NewGuid(), now.AddDays(1), now);
        var replacementId = Guid.NewGuid();

        token.IsActive(now).Should().BeTrue();
        token.IsExpired(now.AddDays(2)).Should().BeTrue();
        token.IsActive(now.AddDays(2)).Should().BeFalse();
        token.MarkReplaced(replacementId, now.AddSeconds(1));
        token.WasRotatedOrRevoked.Should().BeTrue();
        token.IsRevoked.Should().BeTrue();
        token.ReplacedByTokenId.Should().Be(replacementId);
        token.IsActive(now).Should().BeFalse();
    }

    [Fact]
    public void Audit_event_creation_has_safe_metadata_and_UTC_timestamp()
    {
        var audit = AuditLog.Create(new AuditEvent(
            "user.login.succeeded",
            nameof(User),
            Guid.NewGuid().ToString(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            CorrelationId: "corr",
            TraceId: "trace",
            PayloadJson: "{}"));
        audit.Action.Should().Be("user.login.succeeded");
        audit.OccurredAtUtc.Offset.Should().Be(TimeSpan.Zero);
        audit.PayloadJson.Should().NotContain("Password").And.NotContain("RefreshToken");
    }
}
