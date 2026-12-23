using FluentAssertions;
using PortfolioRisk.Api.Controllers;
using PortfolioRisk.RiskGrpc.V1;
using Xunit;

namespace PortfolioRisk.ContractTests;

public sealed class AdvancedRiskResponseSourceTests
{
    [Fact]
    public void ToAdvancedRiskResponse_uses_actual_provider_source()
    {
        var response = new AdvancedRiskResponse
        {
            Source = "engine",
            CorrelationId = "c1",
            RequestId = "r1",
        };

        var mapped = RiskRequestJson.ToAdvancedRiskResponse(response, "twelvedata");
        var json = System.Text.Json.JsonSerializer.Serialize(mapped);
        using var doc = System.Text.Json.JsonDocument.Parse(json);

        doc.RootElement.GetProperty("source").GetString().Should().Be("twelvedata");
        doc.RootElement.GetProperty("delayedFlag").GetBoolean().Should().BeTrue();
    }
}
