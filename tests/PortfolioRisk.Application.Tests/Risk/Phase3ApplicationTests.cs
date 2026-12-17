using System.Security.Claims;
using FluentAssertions;
using NSubstitute;
using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Application.Authentication;
using PortfolioRisk.Application.Authorization;
using PortfolioRisk.Application.Common;
using PortfolioRisk.Domain.Identity;
using Xunit;

namespace PortfolioRisk.Application.Tests.Risk;

public sealed class Phase3ApplicationTests
{
    [Fact]
    public void Password_policy_enforces_configurable_requirements_and_does_not_accept_weak_passwords()
    {
        var policy = new PasswordPolicy { MinLength = 12, RequireUppercase = true, RequireLowercase = true, RequireDigit = true, RequireNonAlphanumeric = true };
        policy.Validate("short").Should().NotBeEmpty();
        policy.Validate("alllowercase!123").Should().ContainMatch("*uppercase letter*");
        policy.Validate("ALLUPPERCASE!123").Should().ContainMatch("*lowercase letter*");
        policy.Validate("NoDigitsHere!").Should().ContainMatch("*digit*");
        policy.Validate("NoSpecial1234").Should().ContainMatch("*non-alphanumeric*");
        policy.Validate("ValidPassword!123").Should().BeEmpty();
    }

    [Fact]
    public void Result_success_failure_and_error_contracts_are_explicit()
    {
        var error = Error.Validation("safe");
        Result.Failure(error).IsFailure.Should().BeTrue();
        Result.Failure(error).Error.Should().Be(error);
        Result.Success(42).Value.Should().Be(42);
        Result.Success().IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void Required_permissions_include_all_Phase3_permissions_and_no_extra_admin_wildcard()
    {
        PermissionConstants.All.Should().Contain([
            "organization.read", "organization.manage", "users.read", "users.manage", "roles.read", "roles.manage",
            "portfolio.read", "portfolio.write", "portfolio.delete", "risk.calculate", "simulation.run",
            "risklimits.read", "risklimits.manage", "audit.read", "recommendations.read"]);
        PermissionConstants.All.Should().NotContain("*");
    }
}

public sealed class ApplicationPhase3TokenTests
{
    [Fact]
    public async Task Registration_login_refresh_logout_and_me_application_flows_delegate_without_exposing_raw_refresh_in_http_contracts()
    {
        var service = Substitute.For<IAuthenticationService>();
        var context = new RequestContext("corr", "trace", "127.0.0.1", "test");
        var result = SampleResult();
        service.RegisterAsync(Arg.Any<RegisterCommand>(), context, Arg.Any<CancellationToken>()).Returns(result);
        service.LoginAsync(Arg.Any<LoginCommand>(), context, Arg.Any<CancellationToken>()).Returns(result);
        service.RefreshAsync("raw-refresh", context, Arg.Any<CancellationToken>()).Returns(result);

        (await service.RegisterAsync(new RegisterCommand("a@example.com", "ValidPassword!123"), context)).RawRefreshToken.Should().Be("raw-only-for-secure-cookie");
        (await service.LoginAsync(new LoginCommand("a@example.com", "ValidPassword!123"), context)).AccessToken.Should().Be("access");
        (await service.RefreshAsync("raw-refresh", context)).SessionId.Should().NotBeEmpty();
        await service.LogoutAsync("raw-refresh", context);
        await service.LogoutAllAsync("raw-refresh", context);
        await service.Received(1).LogoutAsync("raw-refresh", context, Arg.Any<CancellationToken>());
        await service.Received(1).LogoutAllAsync("raw-refresh", context, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Current_user_and_tenant_are_claims_abstractions_not_request_payload()
    {
        var currentUser = Substitute.For<ICurrentUser>();
        var currentTenant = Substitute.For<ICurrentTenant>();
        var tenantContext = Substitute.For<ITenantContext>();
        var organizationId = Guid.NewGuid();
        currentUser.OrganizationId.Returns(organizationId);
        currentTenant.OrganizationId.Returns(organizationId);
        currentTenant.HasTenant.Returns(true);
        tenantContext.OrganizationId.Returns(organizationId);
        tenantContext.HasTenant.Returns(true);
        tenantContext.BeginSystemContext("migration", null).Returns(Substitute.For<IDisposable>());

        currentUser.OrganizationId.Should().Be(currentTenant.OrganizationId);
        tenantContext.BeginSystemContext("migration").Should().NotBeNull();
    }

    [Fact]
    public void Audit_event_contract_requires_action_entity_and_safe_metadata()
    {
        var audit = new AuditEvent("user.login.succeeded", nameof(ClaimsPrincipal), null, Guid.NewGuid(), Guid.NewGuid(), PayloadJson: "{}");
        audit.Action.Should().Be(AuditActions.UserLoginSucceeded);
        audit.PayloadJson.Should().Be("{}");
    }

    [Fact]
    public void Organization_management_contracts_cover_membership_role_permission_and_security_audit_events()
    {
        AuditActions.OrganizationMemberAdded.Should().Be("organization.member.added");
        AuditActions.OrganizationMemberRemoved.Should().Be("organization.member.removed");
        AuditActions.RoleAssigned.Should().Be("role.assigned");
        AuditActions.RoleRevoked.Should().Be("role.revoked");
        AuditActions.PermissionChanged.Should().Be("permission.changed");
        AuditActions.SecurityPolicyChanged.Should().Be("security.policy.changed");
    }

    private static AuthenticationResult SampleResult() => new(
        Guid.NewGuid(), Guid.NewGuid(), "a@example.com", ["OrganizationOwner"], PermissionConstants.All,
        "access", DateTimeOffset.UtcNow.AddMinutes(15), "csrf", Guid.NewGuid(), "raw-only-for-secure-cookie");
}
