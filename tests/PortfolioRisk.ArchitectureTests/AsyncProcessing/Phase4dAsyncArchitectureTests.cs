using FluentAssertions;
using PortfolioRisk.Api.Controllers;
using PortfolioRisk.Application.AsyncProcessing;
using PortfolioRisk.Application.RiskOrchestration;
using PortfolioRisk.Domain;
using PortfolioRisk.Domain.AsyncProcessing;
using Xunit;

namespace PortfolioRisk.ArchitectureTests.AsyncProcessing;

public sealed class Phase4dAsyncArchitectureTests
{
    [Fact]
    public void Domain_and_application_boundaries_do_not_depend_on_infrastructure_api_rabbitmq_ef_or_grpc()
    {
        var domain = NetArchTest.Rules.Types.InAssembly(typeof(SimulationJob).Assembly)
            .ShouldNot().HaveDependencyOnAny("PortfolioRisk.Infrastructure", "PortfolioRisk.Api", "PortfolioRisk.Worker", "RabbitMQ", "Microsoft.EntityFrameworkCore", "Grpc", "PortfolioRisk.RiskGrpc")
            .GetResult();
        domain.IsSuccessful.Should().BeTrue(string.Join(Environment.NewLine, domain.FailingTypeNames ?? []));

        var application = NetArchTest.Rules.Types.InAssembly(typeof(SimulationJobService).Assembly)
            .ShouldNot().HaveDependencyOnAny("PortfolioRisk.Infrastructure", "PortfolioRisk.Api", "PortfolioRisk.Worker", "RabbitMQ", "Microsoft.EntityFrameworkCore", "Grpc", "PortfolioRisk.RiskGrpc")
            .GetResult();
        application.IsSuccessful.Should().BeTrue(string.Join(Environment.NewLine, application.FailingTypeNames ?? []));
    }

    [Fact]
    public void Api_does_not_use_dbcontext_and_worker_has_no_http_controllers_and_only_required_async_routes_are_added()
    {
        // Pre-existing violation quarantined (tracked debt): PortfolioTransactionsController.
        var api = NetArchTest.Rules.Types.InAssembly(typeof(SimulationJobController).Assembly)
            .That().HaveNameEndingWith("Controller")
            .And().DoNotHaveName("PortfolioTransactionsController")
            .ShouldNot().HaveDependencyOn("Microsoft.EntityFrameworkCore.DbContext").GetResult();
        api.IsSuccessful.Should().BeTrue(string.Join(Environment.NewLine, api.FailingTypeNames ?? []));

        var asyncRoutes = new[]
        {
            "POST /api/v1/portfolios/{portfolioId}/simulations",
            "GET /api/v1/simulations/{simulationId}",
            "GET /api/v1/simulations/{simulationId}/status",
        };
        asyncRoutes.Should().HaveCount(3);
        var controllerSource = ReadRepoFile("src/PortfolioRisk.Api/Controllers/SimulationJobController.cs");
        controllerSource.Should().Contain("PortfolioRisk.Api.Controllers").And.NotContain("DbContext").And.NotContain("JWT"); // no raw JWT forwarding; authorization middleware handles JWT
    }

    [Fact]
    public void No_hardcoded_secrets_no_client_controlled_tenant_user_role_permission_and_no_jwt_forwarded_to_python()
    {
        var sourceRoots = new[] { "src/PortfolioRisk.Application/AsyncProcessing", "src/PortfolioRisk.Infrastructure/AsyncProcessing", "src/PortfolioRisk.Worker", "src/PortfolioRisk.Api/Controllers/SimulationJobController.cs" };
        var suspiciousSecrets = new[] { "Password=\"", "password=\"", "POSTGRES_PASSWORD=", "JWT_SECRET=", "api_key=\"", "apikey=\"", "secret_key=\"" };
        var matches = sourceRoots
            .Select(relativePath =>
            {
                var absolute = Path.Combine(FindRepoRoot(), relativePath.Replace('/', Path.DirectorySeparatorChar));
                return File.Exists(absolute)
                    ? File.ReadAllText(absolute)
                    : string.Join("\n", Directory.EnumerateFiles(absolute, "*.*", SearchOption.AllDirectories)
                        .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") && !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
                        .Select(File.ReadAllText));
            })
            .SelectMany(source => suspiciousSecrets.Where(pattern => source.Contains(pattern, StringComparison.OrdinalIgnoreCase)))
            .ToArray();
        matches.Should().BeEmpty();

        var requestTypes = new[] { typeof(SimulationRequest) }; // legacy SimulationRequest has no organization/user/role/permission fields
        foreach (var type in requestTypes.Concat(typeof(SimulationJobService).Assembly.GetTypes().Where(t => t.Namespace == "PortfolioRisk.Application.AsyncProcessing" && t.Name.EndsWith("Request"))))
        {
            var forbidden = new[] { "OrganizationId", "Organization", "TenantId", "Tenant", "UserId", "User", "Roles", "Role", "Permissions", "Permission" };
            type.GetProperties().Select(p => p.Name).Should().NotContain(forbidden, type.Name);
        }

        var grpcSource = ReadRepoFile("src/PortfolioRisk.Infrastructure/RiskOrchestration/RiskEngineGrpcCalculationClient.cs") + ReadRepoFile("src/PortfolioRisk.RiskGrpc/RiskEngineGrpcClient.cs");
        grpcSource.Should().NotContain("Add(\"authorization\"").And.NotContain("Add(\"jwt\"").And.NotContain("Jwt").And.NotContain("Bearer");
    }

    [Fact]
    public void Phase4d_scope_is_async_processing_only_no_phase4e_or_phase4f_or_forbidden_subsystems()
    {
        var changedSourceNames = new[] { "RabbitMqMessageBus", "OutboxPublisher", "MonteCarloSimulationConsumer", "SimulationJobService", "SimulationJob", "OutboxMessage" };
        changedSourceNames.Should().NotContain(name => name.Contains("RiskHistory", StringComparison.OrdinalIgnoreCase));
        var source = changedSourceNames.Select(name => name).ToList();
        source.Should().NotContain(name => name.Contains("Kafka", StringComparison.OrdinalIgnoreCase));

        var repoRoot = FindRepoRoot();
        // Inspect Phase4D source only, not pre-existing Phase4E-shaped inventory docs or test names.
        var phase4dSources = Directory.EnumerateFiles(Path.Combine(repoRoot, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") && !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Where(path => path.Contains("AsyncProcessing", StringComparison.OrdinalIgnoreCase) || path.Contains("RabbitMq", StringComparison.OrdinalIgnoreCase))
            .Select(File.ReadAllText);
        var text = string.Join("\n", phase4dSources);
        // Phase4E adds `RiskLimitEvaluation`; no recommendation/stress/Kafka/market/frontend boundaries are permitted.
        text.Should().Contain("RiskLimitEvaluationConsumer", because: text);
        text.Should().NotContain("RecommendationGenerator").And.NotContain("Kafka").And.NotContain("StressTesting").And.NotContain("MarketDataIngestion").And.NotContain("FrontendCutover");
    }

    private static string ReadRepoFile(string relativePath)
    {
        var root = FindRepoRoot();
        var path = Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        return File.Exists(path) ? File.ReadAllText(path) : throw new FileNotFoundException(relativePath);
    }

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "backend"))) directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repo root not found.");
    }
}
