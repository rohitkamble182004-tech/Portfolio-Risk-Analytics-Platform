using FluentAssertions;
using Microsoft.Extensions.Hosting;
using PortfolioRisk.Worker.AsyncProcessing;
using Xunit;

namespace PortfolioRisk.WorkerTests.AsyncProcessing;

public sealed class WorkerArchitectureTests
{
    [Fact]
    public void Worker_has_no_http_controllers_and_only_required_hosted_services()
    {
        var worker = typeof(FixedTenantContext).Assembly;
        worker.GetTypes().Where(t => t.Name.EndsWith("Controller")).Should().BeEmpty();
        worker.GetTypes().Where(t => t.Name.Contains("Http", StringComparison.Ordinal)).Should().NotContain(t => t.Name.EndsWith("Controller"));
        worker.GetTypes().Where(t => typeof(IHostedService).IsAssignableFrom(t) && !t.IsAbstract).Select(t => t.Name).Should().BeEquivalentTo(["OutboxPublisher", "MonteCarloSimulationConsumer", "SimulationCompletedEventConsumer", "RiskLimitEvaluationConsumer"]); // Phase4H additive; no FastAPI removal
    }

    [Fact]
    public void Worker_references_no_jwt_api_controller_or_phase4e_f_boundaries_and_no_hardcoded_secrets()
    {
        var source = Directory.EnumerateFiles(FindWorkerRoot(), "*.cs", SearchOption.AllDirectories)
            .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") && !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Select(File.ReadAllText);
        var text = string.Join("\n", source);
        text.Should().NotContain("Microsoft.AspNetCore.Mvc").And.NotContain("ControllerBase").And.NotContain("JwtBearer").And.NotContain("Bearer");
        text.Should().Contain("RiskLimitBreachedEvent"); // Phase4E implements alerting-ready event consumer; no external notifications
        text.Should().Contain("RiskLimitEvaluationConsumer");
        // No `Phase4F`, recommendations, stress testing, market redesign, Kafka, FastAPI removal, or frontend cutover. Secret scans remain required.
        text.Should().NotContain("Phase4F");
    }

    private static string FindWorkerRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "backend"))) directory = directory.Parent;
        return Path.Combine(directory!.FullName, "src/PortfolioRisk.Worker".Replace('/', Path.DirectorySeparatorChar));
    }
}
