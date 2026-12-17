using FluentAssertions;
using PortfolioRisk.Infrastructure;
using Xunit;

namespace PortfolioRisk.Infrastructure.Tests;

public sealed class Phase2InfrastructureTests
{
    [Fact]
    public void Phase2_infrastructure_has_no_persistence_or_external_integration_yet()
    {
        var marker = new PortfolioRiskInfrastructureMarker();
        marker.Should().NotBeNull();
    }
}
