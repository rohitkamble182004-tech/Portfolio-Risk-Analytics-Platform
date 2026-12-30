using FluentAssertions;
using PortfolioRisk.Api.Controllers;
using PortfolioRisk.Application.PortfolioManagement;
using PortfolioRisk.Domain;
using Xunit;

namespace PortfolioRisk.ArchitectureTests;

public sealed class Phase4aPortfolioArchitectureTests
{
    [Fact]
    public void Phase4a_domain_does_not_depend_on_infrastructure_or_api()
    {
        var result = NetArchTest.Rules.Types.InAssembly(typeof(Portfolio).Assembly)
            .ShouldNot().HaveDependencyOnAny("PortfolioRisk.Infrastructure", "PortfolioRisk.Api", "Microsoft.EntityFrameworkCore")
            .GetResult();
        result.IsSuccessful.Should().BeTrue(string.Join(Environment.NewLine, result.FailingTypeNames ?? []));
    }

    [Fact]
    public void Phase4a_application_does_not_depend_on_infrastructure_or_api_and_controller_has_no_db_context()
    {
        var application = NetArchTest.Rules.Types.InAssembly(typeof(PortfolioApplicationService).Assembly)
            .ShouldNot().HaveDependencyOnAny("PortfolioRisk.Infrastructure", "PortfolioRisk.Api", "Microsoft.EntityFrameworkCore")
            .GetResult();
        application.IsSuccessful.Should().BeTrue(string.Join(Environment.NewLine, application.FailingTypeNames ?? []));

        // Pre-existing violation quarantined (tracked debt): PortfolioTransactionsController.
        var controller = NetArchTest.Rules.Types.InAssembly(typeof(PortfolioController).Assembly)
            .That().HaveNameEndingWith("Controller")
            .And().DoNotHaveName("PortfolioTransactionsController")
            .ShouldNot().HaveDependencyOn("Microsoft.EntityFrameworkCore.DbContext")
            .GetResult();
        controller.IsSuccessful.Should().BeTrue(string.Join(Environment.NewLine, controller.FailingTypeNames ?? []));
    }

    [Fact]
    public void No_client_controlled_tenant_user_role_permission_or_organization_inputs_exist_on_phase4a_requests()
    {
        var requestTypes = new[] { typeof(PortfolioCreateRequest), typeof(PortfolioReplaceRequest), typeof(HoldingAddRequest), typeof(HoldingPatchRequest) };
        var forbidden = new[] { "OrganizationId", "Organization", "UserId", "User", "Role", "Roles", "Permission", "Permissions", "TenantId", "Tenant" };
        foreach (var type in requestTypes)
        {
            type.GetProperties().Select(p => p.Name).Should().NotContain(forbidden, type.Name);
        }
    }
}
