using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Domain;
using PortfolioRisk.Domain.Identity;
using PortfolioRisk.Infrastructure.AI;
using PortfolioRisk.Infrastructure.Persistence;
using Xunit;

namespace PortfolioRisk.Infrastructure.Tests;

public sealed class M6AiToolAuthzTests : IClassFixture<Phase3PostgresFixture>
{
    private readonly Phase3PostgresFixture _fixture;
    public M6AiToolAuthzTests(Phase3PostgresFixture fixture) { _fixture = fixture; }

    private static (PortfolioRiskDbContext ctx, ITenantContext tenant) CtxFor(Phase3PostgresFixture fixture, Guid orgId)
    {
        var tenant = Substitute.For<ITenantContext>();
        tenant.OrganizationId.Returns(orgId);
        tenant.HasTenant.Returns(true);
        tenant.IsSystemContext.Returns(false);
        return (fixture.CreateContext(tenant), tenant);
    }

    [Fact]
    public async Task GetPortfolioSummary_denies_cross_tenant_access()
    {
        var orgA = Guid.NewGuid();
        var orgB = Guid.NewGuid();
        var (ctxA, _) = CtxFor(_fixture, orgA);
        var (ctxB, _) = CtxFor(_fixture, orgB);

        // seed orgs (ignore filters for setup)
        var setup = _fixture.CreateContext(TenantForSystem());
        foreach (var orgId in new[] { orgA, orgB })
        {
            if (!await setup.Organizations.IgnoreQueryFilters().AnyAsync(o => o.Id == orgId))
            {
                setup.Organizations.Add(new Organization(orgId, $"Org-{orgId:N}", $"org-{orgId:N}", true, DateTimeOffset.UtcNow));
                await setup.SaveChangesAsync();
            }
        }

        var portfolioA = Portfolio.Create(orgA, "A-Portfolio", null, "USD", null, DateTimeOffset.UtcNow);
        ctxA.Portfolios.Add(portfolioA);
        await ctxA.SaveChangesAsync();

        var tool = new GetPortfolioSummaryTool(ctxB);
        var act = () => tool.ExecuteAsync(userId: Guid.NewGuid().ToString(), organizationId: orgB.ToString(), portfolioId: portfolioA.Id);

        await act.Should().ThrowAsync<UnauthorizedAccessException>()
            .WithMessage("*Forbidden*");
    }

    [Fact]
    public async Task GetPortfolioSummary_returns_holdings_for_same_org_and_no_cross_org_leak()
    {
        var orgA = Guid.NewGuid();
        var setup = _fixture.CreateContext(TenantForSystem());
        if (!await setup.Organizations.IgnoreQueryFilters().AnyAsync(o => o.Id == orgA))
        {
            setup.Organizations.Add(new Organization(orgA, $"Org-{orgA:N}", $"org-{orgA:N}", true, DateTimeOffset.UtcNow));
            await setup.SaveChangesAsync();
        }

        var (ctxA, _) = CtxFor(_fixture, orgA);
        var portfolio = Portfolio.Create(orgA, "Risky", null, "USD", null, DateTimeOffset.UtcNow);
        ctxA.Portfolios.Add(portfolio);
        ctxA.Holdings.Add(Holding.Create(portfolio.Id, orgA, "AAPL", 10m, 100m, "equity"));
        await ctxA.SaveChangesAsync();

        var tool = new GetPortfolioSummaryTool(ctxA);
        var (json, _) = await tool.ExecuteAsync(Guid.NewGuid().ToString(), orgA.ToString(), portfolio.Id);

        json.Should().Contain("AAPL");
        json.Should().Contain("GetPortfolioSummary");
        json.Should().Contain(orgA.ToString());
    }

    private static ITenantContext TenantForSystem()
    {
        var tenant = Substitute.For<ITenantContext>();
        tenant.OrganizationId.Returns(Guid.Empty);
        tenant.HasTenant.Returns(false);
        tenant.IsSystemContext.Returns(true);
        return tenant;
    }
}
