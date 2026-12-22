using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NSubstitute;
using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Application.Abstractions.AI;
using PortfolioRisk.Domain;
using PortfolioRisk.Domain.Identity;
using PortfolioRisk.Infrastructure.AI;
using PortfolioRisk.Infrastructure.Persistence;
using Xunit;

namespace PortfolioRisk.Infrastructure.Tests;

public sealed class M8ToolAuthzTests : IClassFixture<Phase3PostgresFixture>
{
    private readonly Phase3PostgresFixture _fixture;
    public M8ToolAuthzTests(Phase3PostgresFixture fixture) { _fixture = fixture; }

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
    public async Task Report_generation_denies_cross_tenant_portfolio_access()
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

        var options = Options.Create(new AiOptions
        {
            Gemini = new GeminiOptions { FreeTier = false },
            Groq = new GroqOptions { FreeTier = false }
        });

        var svc = new ReportGenerationService(new GetPortfolioSummaryTool(ctxB), new GetRiskMetricsTool(ctxB), options);
        var act = () => svc.GenerateAsync(Guid.NewGuid().ToString(), orgB.ToString(), new ReportRequest(portfolioA.Id, "synthetic", "md"));

        await act.Should().ThrowAsync<UnauthorizedAccessException>().WithMessage("*Forbidden*");
    }

    [Fact]
    public async Task GetRecentNews_is_public_and_returns_unavailable_when_not_configured()
    {
        var httpFactory = Substitute.For<IHttpClientFactory>();
        var options = Options.Create(new AiOptions { News = new NewsOptions { ApiKey = "", Provider = "finnhub" } });
        var tool = new GetRecentNewsTool(httpFactory, options);

        var (json, _) = await tool.ExecuteAsync("AAPL");

        json.Should().Contain("\"status\":\"unavailable\"");
        json.Should().Contain("news feed not configured");
        json.Should().Contain("\"headlines\":[]");
    }
}
