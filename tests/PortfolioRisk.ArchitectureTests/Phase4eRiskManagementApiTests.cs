using System.Reflection;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using PortfolioRisk.Api.Controllers;
using PortfolioRisk.Application.Authorization;
using Xunit;

namespace PortfolioRisk.ArchitectureTests;

public sealed class Phase4eRiskManagementApiTests
{
    [Fact]
    public void Required_risk_history_limits_breaches_routes_permissions_and_pagination_filters_are_exposed()
    {
        var type = typeof(RiskManagementController);
        var typeRoute = type.GetCustomAttribute<RouteAttribute>()!.Template;
        typeRoute.Should().Be("api/v{version:apiVersion}/portfolios");
        type.GetCustomAttribute<AuthorizeAttribute>().Should().NotBeNull();

        var history = type.GetMethod(nameof(RiskManagementController.RiskHistory))!;
        HttpRoute(history).Template.Should().Be("{portfolioId:guid}/risk-history");
        HttpRoute(history).Method.Should().Be("GET");
        history.GetCustomAttribute<AuthorizeAttribute>()!.Policy.Should().Be(PermissionConstants.RiskCalculate);
        Parameters(history).Should().Contain(["portfolioId", "from", "to", "method", "status", "calculationType", "page", "pageSize", "sortBy", "sortDirection"]);

        var historyDetail = type.GetMethod(nameof(RiskManagementController.RiskHistoryDetail))!;
        HttpRoute(historyDetail).Template.Should().Be("{portfolioId:guid}/risk-history/{riskHistoryId:guid}");
        historyDetail.GetCustomAttribute<AuthorizeAttribute>()!.Policy.Should().Be(PermissionConstants.RiskCalculate);

        var list = type.GetMethod(nameof(RiskManagementController.ListRiskLimits))!;
        HttpRoute(list).Template.Should().Be("{portfolioId:guid}/risk-limits");
        list.GetCustomAttribute<AuthorizeAttribute>()!.Policy.Should().Be(PermissionConstants.RiskLimitsRead);
        Parameters(list).Should().Contain(["portfolioId", "enabled", "page", "pageSize"]);

        var create = type.GetMethod(nameof(RiskManagementController.CreateRiskLimit))!;
        HttpRoute(create).Template.Should().Be("{portfolioId:guid}/risk-limits");
        HttpRoute(create).Method.Should().Be("POST");
        create.GetCustomAttribute<AuthorizeAttribute>()!.Policy.Should().Be(PermissionConstants.RiskLimitsManage);

        var update = type.GetMethod(nameof(RiskManagementController.UpdateRiskLimit))!;
        HttpRoute(update).Template.Should().Be("{portfolioId:guid}/risk-limits/{riskLimitId:guid}");
        HttpRoute(update).Method.Should().Be("PUT");
        update.GetCustomAttribute<AuthorizeAttribute>()!.Policy.Should().Be(PermissionConstants.RiskLimitsManage);

        var delete = type.GetMethod(nameof(RiskManagementController.DeleteRiskLimit))!;
        HttpRoute(delete).Template.Should().Be("{portfolioId:guid}/risk-limits/{riskLimitId:guid}");
        HttpRoute(delete).Method.Should().Be("DELETE");
        delete.GetCustomAttribute<AuthorizeAttribute>()!.Policy.Should().Be(PermissionConstants.RiskLimitsManage);

        var breaches = type.GetMethod(nameof(RiskManagementController.RiskLimitBreaches))!;
        HttpRoute(breaches).Template.Should().Be("{portfolioId:guid}/risk-limit-breaches");
        breaches.GetCustomAttribute<AuthorizeAttribute>()!.Policy.Should().Be(PermissionConstants.RiskLimitsRead);
        Parameters(breaches).Should().Contain(["portfolioId", "page", "pageSize"]);

        typeof(SimulationController).GetMethods().SelectMany(m => m.GetCustomAttributes<AuthorizeAttribute>()).Select(a => a.Policy).Should().Contain(PermissionConstants.SimulationRun);
        typeof(RiskController).GetMethods().SelectMany(m => m.GetCustomAttributes<AuthorizeAttribute>()).Select(a => a.Policy).Should().Contain(PermissionConstants.RiskCalculate);
        typeof(RiskController).GetMethods().Concat(typeof(SimulationController).GetMethods()).SelectMany(m => m.GetCustomAttributes<AuthorizeAttribute>()).Select(a => a.Policy).Should().Contain(PermissionConstants.RiskCalculate).And.Contain(PermissionConstants.SimulationRun);
        PermissionConstants.All.Should().Contain([PermissionConstants.RiskLimitsRead, PermissionConstants.RiskLimitsManage, PermissionConstants.RiskCalculate, PermissionConstants.SimulationRun]);
    }

    private static (string Method, string? Template) HttpRoute(MethodInfo method)
    {
        var attribute = method.GetCustomAttributes<HttpMethodAttribute>().Single();
        return (attribute.HttpMethods.Single(), attribute.Template);
    }

    private static List<string> Parameters(MethodInfo method) => method.GetParameters().Select(p => p.Name!).ToList();
}
