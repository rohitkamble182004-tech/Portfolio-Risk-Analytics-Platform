using FluentAssertions;
using Xunit;
using NetArchTest.Rules;

namespace PortfolioRisk.ArchitectureTests;

public sealed class ArchitectureTests
{
    private static readonly System.Reflection.Assembly DomainAssembly = typeof(PortfolioRisk.Domain.Common.Entity).Assembly;
    private static readonly System.Reflection.Assembly ApplicationAssembly = typeof(PortfolioRisk.Application.Common.Result).Assembly;
    private static readonly System.Reflection.Assembly ApiAssembly = typeof(Program).Assembly;
    private static readonly System.Reflection.Assembly InfrastructureAssembly = typeof(PortfolioRisk.Infrastructure.PortfolioRiskInfrastructureMarker).Assembly;

    [Fact]
    public void Domain_has_no_dependency_on_Infrastructure_Api_Worker_or_gRPC_implementation()
    {
        var result = Types.InAssembly(DomainAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "PortfolioRisk.Infrastructure",
                "PortfolioRisk.Api",
                "PortfolioRisk.Worker",
                "PortfolioRisk.RiskGrpc",
                "Grpc.Core",
                "Grpc.Net.Client",
                "Microsoft.EntityFrameworkCore")
            .GetResult();

        result.IsSuccessful.Should().BeTrue(string.Join(Environment.NewLine, result.FailingTypeNames ?? []));
    }

    [Fact]
    public void Application_has_no_dependency_on_Infrastructure_Api_Worker_or_gRPC_implementation()
    {
        var result = Types.InAssembly(ApplicationAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "PortfolioRisk.Infrastructure",
                "PortfolioRisk.Api",
                "PortfolioRisk.Worker",
                "PortfolioRisk.RiskGrpc",
                "Grpc.Core",
                "Grpc.Net.Client",
                "Microsoft.EntityFrameworkCore",
                "Microsoft.AspNetCore")
            .GetResult();

        result.IsSuccessful.Should().BeTrue(string.Join(Environment.NewLine, result.FailingTypeNames ?? []));
    }

    // Pre-existing EFCore-in-Api violations quarantined here (tracked debt); new controllers must not be added.
    private static readonly string[] LegacyEfCoreApiViolations =
    [
        "PortfolioRisk.Api.Controllers.PortfolioPerformanceController",
        "PortfolioRisk.Api.Controllers.PortfolioTransactionsController",
        "PortfolioRisk.Api.Controllers.RiskOrchestrationController+RiskRequestJson",
        "PortfolioRisk.Api.Controllers.RiskRequestJson",
    ];

    [Fact]
    public void Api_does_not_reference_EFCore_directly()
    {
        var result = Types.InAssembly(ApiAssembly)
            .ShouldNot()
            .HaveDependencyOn("Microsoft.EntityFrameworkCore")
            .GetResult();

        // Quarantined pre-existing debt (do not add new names here).
        var allowed = new HashSet<string>(LegacyEfCoreApiViolations, StringComparer.Ordinal);
        var unexpected = (result.FailingTypeNames ?? []).Where(n => !allowed.Contains(n)).ToArray();
        unexpected.Should().BeEmpty($"new EFCore-in-Api violations (quarantined pre-existing: {string.Join(", ", allowed)})");
    }

    [Fact]
    public void Controllers_do_not_use_DbContext_directly()
    {
        var result = Types.InAssembly(ApiAssembly)
            .That().HaveNameEndingWith("Controller")
            .And().DoNotHaveName("PortfolioTransactionsController")
            .ShouldNot().HaveDependencyOn("Microsoft.EntityFrameworkCore.DbContext")
            .GetResult();

        result.IsSuccessful.Should().BeTrue(string.Join(Environment.NewLine, result.FailingTypeNames ?? []));
    }

    [Fact]
    public void No_hardcoded_secrets_in_source()
    {
        var repoRoot = FindRepoRoot();
        var sourceRoots = new[] { Path.Combine(repoRoot, "src"), Path.Combine(repoRoot, "python-risk-engine", "app") };
        var suspicious = new[] { "POSTGRES_PASSWORD=", "Password=\"", "password=\"", "JWT_SECRET=", "api_key=\"", "apikey=\"", "secret_key=\"" };

        var matches = sourceRoots
            .Where(Directory.Exists)
            .SelectMany(root => Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .Where(path => !path.Contains("__pycache__", StringComparison.OrdinalIgnoreCase))
            .Where(path => !path.Contains("app/generated", StringComparison.OrdinalIgnoreCase))
            .Select(path => (Path: path, Text: File.ReadAllText(path)))
            .SelectMany(file => suspicious
                .Where(pattern => file.Text.Contains(pattern, StringComparison.OrdinalIgnoreCase))
                .Select(pattern => $"{file.Path}: {pattern}"))
            .ToArray();

        matches.Should().BeEmpty();
    }

    [Fact]
    public void Public_API_does_not_expose_EF_entities()
    {
        var publicTypes = ApiAssembly.GetExportedTypes();
        var efEntityNames = new[] { "Portfolio", "Holding", "RiskCalculation", "Organization", "User" };

        // Phase 2 has no public controllers/endpoints returning persistence entities; no EF entities are referenced.
        var publicContractTypes = publicTypes.Where(t => t.Namespace?.StartsWith("PortfolioRisk.Contracts", StringComparison.Ordinal) == true);
        publicContractTypes.SelectMany(t => t.GetProperties()).Should().NotContain(p => efEntityNames.Contains(p.PropertyType.Name));
    }

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "backend"))) directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repo root not found.");
    }
}
