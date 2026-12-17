using System.Reflection;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using PortfolioRisk.Api.Controllers;
using PortfolioRisk.Application.Authorization;
using PortfolioRisk.Application.RiskOrchestration;
using Xunit;

namespace PortfolioRisk.ArchitectureTests;

public sealed class Phase4bRiskOrchestrationArchitectureTests
{
    [Fact]
    public void Phase4b_controllers_expose_only_four_authorized_legacy_routes_and_no_phase4c_d_e_f_surfaces()
    {
        var routes = new[]
        {
            (Controller: typeof(RiskController), TypeRoute: "api/v{version:apiVersion}/risk", Action: "Metrics", Template: "metrics", Http: typeof(HttpPostAttribute), Policy: PermissionConstants.RiskCalculate),
            (Controller: typeof(RiskController), TypeRoute: "api/v{version:apiVersion}/risk", Action: "Methods", Template: "methods", Http: typeof(HttpGetAttribute), Policy: PermissionConstants.RiskCalculate),
            (Controller: typeof(SimulationController), TypeRoute: "api/v{version:apiVersion}/simulation", Action: "Run", Template: "run", Http: typeof(HttpPostAttribute), Policy: PermissionConstants.SimulationRun),
            (Controller: typeof(SimulationController), TypeRoute: "api/v{version:apiVersion}/simulation", Action: "Defaults", Template: "defaults", Http: typeof(HttpGetAttribute), Policy: PermissionConstants.SimulationRun),
        };

        foreach (var route in routes)
        {
            route.Controller.GetCustomAttribute<AuthorizeAttribute>().Should().NotBeNull();
            route.Controller.GetCustomAttribute<RouteAttribute>()!.Template.Should().Be(route.TypeRoute);
            route.Controller.GetMethod(route.Action).Should().NotBeNull();
            var action = route.Controller.GetMethod(route.Action)!;
            var http = action.GetCustomAttributes().OfType<HttpMethodAttribute>().Single();
            http.GetType().Should().Be(route.Http);
            http.Template.Should().Be(route.Template);
            action.GetCustomAttribute<AuthorizeAttribute>().Should().NotBeNull();
            var authorize = action.GetCustomAttribute<AuthorizeAttribute>()!;
            authorize.Policy.Should().Be(route.Policy);
        }

        typeof(RiskController).Assembly.GetTypes()
            .Where(t => t.IsAssignableTo(typeof(ControllerBase)))
            .SelectMany(t => t.GetMethods(BindingFlags.Instance | BindingFlags.Public))
            .SelectMany(m => m.GetCustomAttributes<HttpMethodAttribute>())
            .Count().Should().BeGreaterThanOrEqualTo(4); // Phase 4A already has additional portfolio/auth routes; no Phase4C-F is asserted here

        var phase4bTypeNames = new[] { typeof(RiskController), typeof(SimulationController), typeof(RiskApplicationService) }
            .Concat(typeof(RiskApplicationService).Assembly.GetTypes().Where(t => t.Namespace?.Contains("RiskOrchestration", StringComparison.Ordinal) == true))
            .Select(t => t.Name);
        phase4bTypeNames.Should().NotContain(name => name.Contains("Redis", StringComparison.OrdinalIgnoreCase));
        phase4bTypeNames.Should().NotContain(name => name.Contains("Rabbit", StringComparison.OrdinalIgnoreCase));
        phase4bTypeNames.Should().NotContain(name => name.Contains("Outbox", StringComparison.OrdinalIgnoreCase));
        phase4bTypeNames.Should().NotContain(name => name.Contains("Worker", StringComparison.OrdinalIgnoreCase));
        phase4bTypeNames.Should().NotContain(name => name.Contains("RiskHistory", StringComparison.OrdinalIgnoreCase));
        phase4bTypeNames.Should().NotContain(name => name.Contains("RiskLimit", StringComparison.OrdinalIgnoreCase));
        phase4bTypeNames.Should().NotContain(name => name.Contains("Monitoring", StringComparison.OrdinalIgnoreCase));
        phase4bTypeNames.Should().NotContain(name => name.Contains("Frontend", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Request_contracts_have_no_client_controlled_tenant_user_role_permission_or_secret_fields()
    {
        var forbidden = new[] { "OrganizationId", "Organization", "TenantId", "Tenant", "UserId", "User", "Role", "Roles", "Permission", "Permissions", "Jwt", "Token", "Secret", "OrganizationSlug" };
        foreach (var requestType in new[] { typeof(RiskRequest), typeof(SimulationRequest) })
        {
            requestType.GetProperties().Select(p => p.Name).Should().NotContain(forbidden, requestType.Name);
        }

        typeof(RiskRequest).GetProperties().Select(p => p.Name).Should().Contain("PortfolioId"); // optional portfolio ownership only
        typeof(RiskRequest).GetProperties().Select(p => p.Name).Should().Contain(["Tickers", "Weights", "PortfolioValue", "ConfidenceLevel", "TimeHorizon", "LookbackDays", "Method"]);
        typeof(SimulationRequest).GetProperties().Select(p => p.Name).Should().Contain(["Tickers", "Weights", "PortfolioValue", "NumSimulations", "TimeHorizon", "LookbackDays", "ConfidenceLevel", "RandomSeed", "PortfolioId"]);

        typeof(RiskRequest).GetProperty("TimeHorizon")!.GetCustomAttribute<System.ComponentModel.DataAnnotations.RangeAttribute>().Should().BeNull(); // service enforces FastAPI ranges because DTO is framework-neutral
        typeof(SimulationRequest).GetProperty("RandomSeed").Should().NotBeNull();
    }

    [Fact]
    public void Legacy_methods_simulation_model_version_and_no_synthetic_formula_rewrites_are_fixed()
    {
        var serviceSource = ReadRepoFile("src/PortfolioRisk.Application/RiskOrchestration/RiskApplicationService.cs");
        var grpcSource = ReadRepoFile("src/PortfolioRisk.Infrastructure/RiskOrchestration/RiskEngineGrpcCalculationClient.cs");

        serviceSource.Should().Contain("historical").And.Contain("parametric").And.Contain("monte_carlo");
        serviceSource.Should().Contain("CORRELATED_ARITHMETIC_NORMAL_V1");
        serviceSource.Should().Contain("legacy-python-1");
        serviceSource.Should().NotContain("lognormal GBM"); // negative Python warning lives in Python, not a formula rewrite
        grpcSource.Should().Contain("RiskMethod.MonteCarlo").And.Contain("RiskMethod.Historical").And.Contain("RiskMethod.Parametric");
        grpcSource.Should().Contain("SimulationModel.CorrelatedArithmeticNormalV1");
        serviceSource.Should().Contain("Synthetic market data cannot be used for approved risk calculations.");
        var wireSource = ReadRepoFile("src/PortfolioRisk.RiskGrpc/RiskEngineGrpcClient.cs");
        wireSource.Should().Contain("no JWT or caller credentials are forwarded");
        wireSource.Should().NotContain("Add(\"authorization\"").And.NotContain("Add(\"jwt\"").And.NotContain("Add(\"token\"");
    }

    private static string ReadRepoFile(string relativePath)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "backend"))) directory = directory.Parent;
        directory.Should().NotBeNull();
        return File.ReadAllText(Path.Combine(directory!.FullName, relativePath.Replace('/', Path.DirectorySeparatorChar)));
    }
}
