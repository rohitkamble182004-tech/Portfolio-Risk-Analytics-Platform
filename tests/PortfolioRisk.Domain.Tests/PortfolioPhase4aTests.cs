using FluentAssertions;
using PortfolioRisk.Domain;
using Xunit;

namespace PortfolioRisk.Domain.Tests;

public sealed class PortfolioPhase4aTests
{
    [Fact]
    public void Portfolio_creation_invariants_and_tenant_ownership_are_explicit()
    {
        var organizationId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var portfolio = Portfolio.Create(organizationId, "  Growth  ", " notes ", "USD", "SPY", now);

        portfolio.Id.Should().NotBe(Guid.Empty);
        portfolio.OrganizationId.Should().Be(organizationId);
        portfolio.Name.Should().Be("Growth");
        portfolio.Description.Should().Be("notes");
        portfolio.Value.Should().Be(0m);
        portfolio.CreatedAtUtc.Offset.Should().Be(TimeSpan.Zero);
        portfolio.UpdatedAtUtc.Offset.Should().Be(TimeSpan.Zero);
        FluentActions.Invoking(() => Portfolio.Create(Guid.Empty, "x", null, "USD", null, now)).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => Portfolio.Create(organizationId, " ", null, "USD", null, now)).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => Portfolio.Create(organizationId, new string('x', 129), null, "USD", null, now)).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Holding_creation_invariants_are_decimal_and_tenant_aware()
    {
        var portfolioId = Guid.NewGuid();
        var organizationId = Guid.NewGuid();

        var holding = Holding.Create(portfolioId, organizationId, " aapl ", 1.25m, 12.34m, "equity");

        holding.Id.Should().NotBe(Guid.Empty);
        holding.PortfolioId.Should().Be(portfolioId);
        holding.OrganizationId.Should().Be(organizationId);
        holding.Ticker.Should().Be("AAPL");
        holding.Quantity.Should().Be(1.25m);
        holding.AvgCost.Should().Be(12.34m);
        holding.AssetClass.Should().Be("equity");
        FluentActions.Invoking(() => Holding.Create(portfolioId, organizationId, "AAPL", 0m, 1m)).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => Holding.Create(portfolioId, organizationId, "AAPL", 1m, 0m)).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => Holding.Create(portfolioId, organizationId, "TOO-LONG-TICKER", 1m, 1m)).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Metadata_patch_distinguishes_omitted_fields_from_explicit_nulls_and_replace_preserves_metadata()
    {
        var now = DateTimeOffset.UtcNow;
        var portfolio = Portfolio.Create(Guid.NewGuid(), "Original", "description", "USD", "SPY", now);
        portfolio.PatchMetadata(null, true, null, true, "EUR", true, null, now.AddMinutes(1));
        portfolio.Description.Should().BeNull();
        portfolio.Currency.Should().Be("EUR");
        portfolio.Benchmark.Should().BeNull();

        portfolio.PatchMetadata("Renamed", false, null, false, null, false, null, now.AddMinutes(2));
        portfolio.Name.Should().Be("Renamed");
        portfolio.Description.Should().BeNull();
        portfolio.Currency.Should().Be("EUR");
        portfolio.Benchmark.Should().BeNull();

        portfolio.Replace("Replaced", 10m, now.AddMinutes(3));
        portfolio.Name.Should().Be("Replaced");
        portfolio.Value.Should().Be(10m);
        portfolio.Description.Should().BeNull();
        portfolio.Currency.Should().Be("EUR");
        portfolio.Benchmark.Should().BeNull();
    }
}
