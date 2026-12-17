using System.Text.Json;
using FluentAssertions;
using PortfolioRisk.Application.PortfolioManagement;
using Xunit;

namespace PortfolioRisk.ContractTests;

public sealed class Phase4aPortfolioContractTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DictionaryKeyPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    [Fact]
    public void PortfolioSummary_is_camelCase_and_preserves_legacy_fields()
    {
        var value = new PortfolioSummary(Guid.NewGuid(), "Name", 12.34m, 2, DateTimeOffset.UtcNow, "desc", "USD", "SPY");
        var json = JsonSerializer.Serialize(value, JsonOptions);
        var element = JsonSerializer.Deserialize<JsonElement>(json);

        var names = element.EnumerateObject().Select(p => p.Name).ToList();
        names.Should().Contain(["id", "name", "value", "holdingCount", "createdAt", "description", "currency", "benchmark"]);
        names.Should().NotContain(["holding_count", "created_at", "updated_at", "organizationId", "organization_id"]);
    }

    [Fact]
    public void PortfolioOut_and_HoldingOut_preserve_frontend_fields_and_numeric_shapes()
    {
        var holding = new HoldingOut(Guid.NewGuid(), "AAA", 1.25m, 100.50m, "equity", 110m, 137.5m, .5m, 37m, 36.8m);
        var portfolio = new PortfolioOut(Guid.NewGuid(), "Name", null, "USD", null, [holding], 100m, 137.5m, 37m, 36.8m, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
        var json = JsonSerializer.Serialize(portfolio, JsonOptions);
        var element = JsonSerializer.Deserialize<JsonElement>(json);

        element.EnumerateObject().Select(p => p.Name).Should().Contain(["value", "marketValue", "pnl", "returnPct", "createdAt", "updatedAt", "holdings"]);
        var holdingJson = element.GetProperty("holdings")[0];
        holdingJson.EnumerateObject().Select(p => p.Name).Should().Contain(["avgCost", "assetClass", "currentPrice", "marketValue", "weight", "gainLoss", "gainLossPct"]);
        holdingJson.EnumerateObject().Select(p => p.Name).Should().NotContain(["avg_cost", "asset_class", "current_price", "market_value", "gain_loss", "gain_loss_pct"]);
        holding.Quantity.Should().Be(1.25m); // decimal application contract; no silent double conversion
    }

    [Fact]
    public void PortfolioCreateResponse_and_requests_match_legacy_create_and_compatibility_shapes()
    {
        var response = new PortfolioCreateResponse(Guid.NewGuid(), "Name", "desc", "USD", "SPY");
        var json = JsonSerializer.Serialize(response, JsonOptions);
        var element = JsonSerializer.Deserialize<JsonElement>(json);
        element.EnumerateObject().Select(p => p.Name).Should().Contain(["id", "name", "description", "currency", "benchmark"]);

        var replace = new PortfolioReplaceCommand("Name", [new PortfolioHoldingInput("AAA", 1m, 2m)], 3m);
        replace.Holdings.Should().ContainSingle(h => h.Ticker == "AAA" && h.AvgCost == 2m);
        replace.Value.Should().Be(3m);
        var patch = new PortfolioPatchCommand(Name: "Only name");
        patch.DescriptionProvided.Should().BeFalse(); // PUT full replacement vs PATCH metadata-only are distinct
    }
}
