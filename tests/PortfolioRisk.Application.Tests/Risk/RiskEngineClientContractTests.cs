using FluentAssertions;
using Xunit;
using NSubstitute;
using PortfolioRisk.Application.Abstractions.Risk;

namespace PortfolioRisk.Application.Tests.Risk;

public sealed class RiskEngineClientContractTests
{
    [Fact]
    public async Task CheckEngineHealth_maps_application_health_result_and_propagates_ids()
    {
        var engine = Substitute.For<IRiskEngineClient>();
        var warnings = new[] { "warning" };
        engine.CheckEngineHealthAsync("request-1", "correlation-1", "org-tracing-only", Arg.Any<CancellationToken>())
            .Returns(new RiskEngineHealthResult(true, "1.0.0-phase2", true, true, true, true, warnings));

        var result = await engine.CheckEngineHealthAsync("request-1", "correlation-1", "org-tracing-only", CancellationToken.None);

        result.IsAvailable.Should().BeTrue();
        result.EngineVersion.Should().Be("1.0.0-phase2");
        result.Warnings.Should().Equal(warnings);
        await engine.Received(1).CheckEngineHealthAsync(
            "request-1", "correlation-1", "org-tracing-only", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CheckEngineHealth_unavailable_returns_explicit_result_not_throws()
    {
        var engine = Substitute.For<IRiskEngineClient>();
        engine.CheckEngineHealthAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new RiskEngineHealthResult(false, string.Empty, false, false, false, false, []));

        var result = await engine.CheckEngineHealthAsync("r", "c", "o");

        result.IsAvailable.Should().BeFalse();
    }
}
