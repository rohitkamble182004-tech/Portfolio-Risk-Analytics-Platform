using System.Reflection;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using PortfolioRisk.Api.Controllers;
using Xunit;

namespace PortfolioRisk.ArchitectureTests;

public sealed class Phase4fFrontendCutoverTests
{
    [Fact]
    public void Synchronous_and_async_simulation_and_phase4e_routes_remain_registered()
    {
        // Phase4F frontend cutover rewires frontend calls; backend routes are retained (sync compatibility + async + Phase4E).

        // Synchronous POST /api/v1/simulation/run retained
        var runMethod = typeof(SimulationController).GetMethod(nameof(SimulationController.Run))!;
        typeof(SimulationController).GetCustomAttribute<RouteAttribute>()!.Template.Should().Be("api/v{version:apiVersion}/simulation");
        var runHttp = runMethod.GetCustomAttributes<HttpMethodAttribute>().Single();
        runHttp.HttpMethods.Should().ContainSingle("POST");
        runHttp.Template.Should().Be("run");

        // Async POST /api/v1/portfolios/{portfolioId}/simulations
        var create = typeof(SimulationJobController).GetMethod(nameof(SimulationJobController.Create))!;
        create.GetCustomAttributes<HttpMethodAttribute>().Single().HttpMethods.Should().ContainSingle("POST");
        var createRoute = create.GetCustomAttribute<RouteAttribute>()!;
        createRoute.Template.Should().Be("api/v{version:apiVersion}/portfolios/{portfolioId:guid}/simulations");

        // Async GET /api/v1/simulations/{simulationId}/status
        var status = typeof(SimulationJobController).GetMethod(nameof(SimulationJobController.Status))!;
        status.GetCustomAttributes<HttpMethodAttribute>().Single().HttpMethods.Should().ContainSingle("GET");
        status.GetCustomAttribute<RouteAttribute>()!.Template.Should().Be("api/v{version:apiVersion}/simulations/{simulationId:guid}/status");

        // Async GET /api/v1/simulations/{simulationId}
        var result = typeof(SimulationJobController).GetMethod(nameof(SimulationJobController.Result))!;
        result.GetCustomAttributes<HttpMethodAttribute>().Single().HttpMethods.Should().ContainSingle("GET");
        result.GetCustomAttribute<RouteAttribute>()!.Template.Should().Be("api/v{version:apiVersion}/simulations/{simulationId:guid}");

        // Phase4E risk history + limits retained
        var riskMgmt = typeof(RiskManagementController);
        var routes = riskMgmt.GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .SelectMany(m => m.GetCustomAttributes<HttpMethodAttribute>().Select(a => (a.Template ?? string.Empty)))
            .ToList();
        routes.Should().Contain(r => r.Contains("risk-history"));
        routes.Should().Contain(r => r.Contains("risk-limits"));
        routes.Should().Contain(r => r.Contains("risk-limit-breaches"));
    }
}
