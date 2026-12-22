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

public sealed class M7ToolAuthzTests : IClassFixture<Phase3PostgresFixture>
{
    private readonly Phase3PostgresFixture _fixture;
    public M7ToolAuthzTests(Phase3PostgresFixture fixture) { _fixture = fixture; }

    private static (PortfolioRiskDbContext ctx, ITenantContext tenant) CtxFor(Phase3PostgresFixture fixture, Guid orgId)
    {
        var tenant = Substitute.For<ITenantContext>();
        tenant.OrganizationId.Returns(orgId);
        tenant.HasTenant.Returns(true);
        tenant.IsSystemContext.Returns(false);
        return (fixture.CreateContext(tenant), tenant);
    }

    private static ITenantContext TenantForSystem()
    {
        var tenant = Substitute.For<ITenantContext>();
        tenant.OrganizationId.Returns(Guid.Empty);
        tenant.HasTenant.Returns(false);
        tenant.IsSystemContext.Returns(true);
        return tenant;
    }

    [Fact]
    public async Task GetRiskMetrics_denies_cross_tenant_access()
    {
        var orgA = Guid.NewGuid();
        var orgB = Guid.NewGuid();
        var (ctxA, _) = CtxFor(_fixture, orgA);
        var (ctxB, _) = CtxFor(_fixture, orgB);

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

        var tool = new GetRiskMetricsTool(ctxB);
        var act = () => tool.ExecuteAsync(Guid.NewGuid().ToString(), orgB.ToString(), portfolioA.Id);

        await act.Should().ThrowAsync<UnauthorizedAccessException>().WithMessage("*Forbidden*");
    }

    [Fact]
    public async Task GetCompanyFundamentals_denies_cross_tenant_symbol_probe()
    {
        var orgA = Guid.NewGuid();
        var orgB = Guid.NewGuid();
        var (ctxA, _) = CtxFor(_fixture, orgA);
        var (ctxB, _) = CtxFor(_fixture, orgB);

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
        ctxA.Holdings.Add(Holding.Create(portfolioA.Id, orgA, "TSLA", 1m, 100m, "equity"));
        await ctxA.SaveChangesAsync();

        var tool = new GetCompanyFundamentalsTool(ctxB);
        var act = () => tool.ExecuteAsync(Guid.NewGuid().ToString(), orgB.ToString(), "TSLA");

        await act.Should().ThrowAsync<UnauthorizedAccessException>().WithMessage("*Forbidden*");
    }
}
