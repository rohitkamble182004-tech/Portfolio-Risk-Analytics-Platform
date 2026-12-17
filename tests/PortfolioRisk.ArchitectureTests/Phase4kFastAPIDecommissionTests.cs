using System.Reflection;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using PortfolioRisk.Api.Controllers;
using Xunit;

namespace PortfolioRisk.ArchitectureTests;

public sealed class Phase4kFastAPIDecommissionTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    [Fact]
    public void No_frontend_source_references_FastAPI_rollback_flag_or_base_URL()
    {
        // GIVEN: the frontend source tree after Phase 4K Option 2 rollout
        var frontendDir = Path.Combine(RepoRoot, "frontend");
        Directory.Exists(frontendDir).Should().BeTrue($"frontend directory must exist at {frontendDir}");

        // WHEN: searching for FastAPI rollback-related environment variables in env files
        var envVarFiles = Directory.GetFiles(frontendDir, ".env.local", SearchOption.AllDirectories)
            .Where(NotBuildArtifact);
        foreach (var file in envVarFiles)
        {
            var content = File.ReadAllText(file);
            content.Should().NotContain("NEXT_PUBLIC_USE_FASTAPI_ROLLBACK")
                .And.NotContain("NEXT_PUBLIC_FASTAPI_API_URL")
                .And.NotContain("NEXT_PUBLIC_FASTAPI_API_BASE_URL");
        }

        // AND: searching TypeScript/JS source files
        var sourceFiles = Directory.GetFiles(frontendDir, "*.ts", SearchOption.AllDirectories)
            .Concat(Directory.GetFiles(frontendDir, "*.tsx", SearchOption.AllDirectories))
            .Concat(Directory.GetFiles(frontendDir, "*.js", SearchOption.AllDirectories))
            .Where(NotBuildArtifact);

        foreach (var file in sourceFiles)
        {
            var content = File.ReadAllText(file);
            content.Should().NotContain("USE_FASTAPI_ROLLBACK", because: file)
                .And.NotContain("FASTAPI_BASE_URL", because: file)
                .And.NotContain("NEXT_PUBLIC_FASTAPI_API_URL", because: file)
                .And.NotContain("NEXT_PUBLIC_FASTAPI_API_BASE_URL", because: file);
        }
    }

    [Fact]
    public void No_ASPNETCore_or_Worker_source_references_FastAPI_endpoints()
    {
        // ASP.NET Core and Worker source files must not reference FastAPI endpoints
        var apiDir = Path.Combine(RepoRoot, "src", "PortfolioRisk.Api");
        var workerDir = Path.Combine(RepoRoot, "src", "PortfolioRisk.Worker");
        Directory.Exists(apiDir).Should().BeTrue($"API source directory must exist at {apiDir}");
        Directory.Exists(workerDir).Should().BeTrue($"Worker source directory must exist at {workerDir}");

        var apiFiles = Directory.GetFiles(apiDir, "*.cs", SearchOption.AllDirectories)
            .Where(NotBuildArtifact);
        var workerFiles = Directory.GetFiles(workerDir, "*.cs", SearchOption.AllDirectories)
            .Where(NotBuildArtifact);

        foreach (var file in apiFiles)
        {
            var content = File.ReadAllText(file);
            // FastAPI-specific route literal must not be hardcoded in ASP.NET Core source
            content.Should().NotContain("/simulation/run", because: $"{file} should not hardcode a FastAPI route");
        }

        foreach (var file in workerFiles)
        {
            var content = File.ReadAllText(file);
            content.Should().NotContain("FastAPI", because: $"{file}: Worker delegates to gRPC engine, no FastAPI references");
        }
    }

    [Fact]
    public void Synchronous_endpoint_exists_matching_Phase3_decision()
    {
        // The synchronous simulation endpoint POST /api/v1/simulation/run must exist
        // on the ASP.NET Core controller, matching the Phase 3 compatibility decision.
        typeof(SimulationController).GetCustomAttribute<RouteAttribute>()!.Template
            .Should().Be("api/v{version:apiVersion}/simulation");

        var runMethod = typeof(SimulationController).GetMethod(nameof(SimulationController.Run));
        runMethod.Should().NotBeNull($"Synchronous endpoint {nameof(SimulationController.Run)} must exist");

        var runHttp = runMethod!.GetCustomAttributes<HttpMethodAttribute>().Single();
        runHttp.HttpMethods.Should().ContainSingle("POST");
        runHttp.Template.Should().Be("run");
    }

    private static bool NotBuildArtifact(string path)
    {
        var normalized = path.Replace('\\', '/');
        return !normalized.Contains("/obj/")
            && !normalized.Contains("/bin/")
            && !normalized.Contains("/.next/")
            && !normalized.Contains("/node_modules/");
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "src"))
                && Directory.Exists(Path.Combine(dir.FullName, "frontend")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException(
            $"Could not locate repository root (expected 'src' and 'frontend' directories) starting from {AppContext.BaseDirectory}");
    }
}
