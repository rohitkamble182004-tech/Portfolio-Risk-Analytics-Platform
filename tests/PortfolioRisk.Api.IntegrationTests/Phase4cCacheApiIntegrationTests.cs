using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;
using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Application.Authentication;
using PortfolioRisk.Application.Authorization;
using PortfolioRisk.Application.Caching;
using PortfolioRisk.Application.PortfolioManagement;
using PortfolioRisk.Application.RiskOrchestration;
using PortfolioRisk.Domain;
using Xunit;

namespace PortfolioRisk.Api.IntegrationTests;

public sealed class Phase4cCacheApiIntegrationTests
{
    private readonly Guid _organizationId = Guid.NewGuid();
    private readonly Guid _actorUserId = Guid.NewGuid();

    [Fact]
    public async Task Risk_metrics_cache_hit_returns_legacy_shape_and_avoids_python_recalc_with_permission_and_tenant_checks()
    {
        var cache = new ApiCache { HitRisk = true };
        var engine = new ApiEngine();
        var permissions = Permissions(allow: true);
        var portfolios = PortfolioRepository(portfolio: true);
        using var client = CreateClient(cache, engine, permissions, portfolios);
        var portfolioId = Guid.NewGuid();
        portfolios.FindAsync(portfolioId, _organizationId, Arg.Any<CancellationToken>())
            .Returns(Portfolio.Create(_organizationId, "Cached", null, "USD", null, DateTimeOffset.UtcNow));

        var response = await client.PostAsJsonAsync("/api/v1/risk/metrics", new
        {
            tickers = new[] { "AAA" }, weights = new[] { 1m }, method = "historical", portfolio_id = portfolioId,
            organization_id = Guid.NewGuid(), user_id = Guid.NewGuid(), permissions = PermissionConstants.All, // ignored
        });
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);
        var json = JsonDocument.Parse(body).RootElement;
        json.GetProperty("var").GetProperty("varPct").GetDouble().Should().Be(.01);
        json.GetProperty("var").GetProperty("varDollar").GetDouble().Should().Be(100);
        json.GetProperty("cvar").GetProperty("cvarPct").GetDouble().Should().Be(.02);
        json.GetProperty("cvar").GetProperty("cvarDollar").GetDouble().Should().Be(200);
        json.GetProperty("sharpeRatio").GetDouble().Should().Be(1.1);
        json.GetProperty("sortinoRatio").GetDouble().Should().Be(1.2);
        json.GetProperty("maxDrawdown").GetDouble().Should().Be(.3);
        json.GetProperty("annualizedReturn").GetDouble().Should().Be(.1);
        json.GetProperty("annualizedVolatility").GetDouble().Should().Be(.2);
        json.GetProperty("beta").ValueKind.Should().Be(JsonValueKind.Null);
        json.GetProperty("correlationMatrix").GetArrayLength().Should().Be(1);
        json.GetProperty("tickers").EnumerateArray().Single().GetString().Should().Be("AAA");
        engine.RiskCalls.Should().Be(0); // cache hit
        cache.Keys.Single().Should().StartWith($"portfolio-risk:v1:{_organizationId:D}:{portfolioId:D}:");
        await permissions.Received().HasPermissionAsync(_actorUserId, _organizationId, PermissionConstants.RiskCalculate, Arg.Any<CancellationToken>());
        await portfolios.Received().FindAsync(portfolioId, _organizationId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Simulation_cache_hit_returns_legacy_shape_and_simulation_defaults_and_risk_methods_remain_compatible()
    {
        var cache = new ApiCache { HitSimulation = true };
        var engine = new ApiEngine();
        using var client = CreateClient(cache, engine, Permissions(allow: true), PortfolioRepository(portfolio: false));

        var response = await client.PostAsJsonAsync("/api/v1/simulation/run", new
        {
            tickers = new[] { "AAA" }, weights = new[] { 1m }, num_simulations = 100, time_horizon = 30, random_seed = 0,
        });
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);
        var json = JsonDocument.Parse(body).RootElement;
        json.GetProperty("numSimulations").GetInt32().Should().Be(100);
        json.GetProperty("timeHorizon").GetInt32().Should().Be(30);
        json.GetProperty("initialValue").GetDouble().Should().Be(100_000);
        json.GetProperty("finalValues").GetProperty("p5").GetDouble().Should().Be(95);
        json.GetProperty("finalValues").GetProperty("p95").GetDouble().Should().Be(105);
        json.GetProperty("varDollar").GetDouble().Should().Be(5);
        json.GetProperty("cvarDollar").GetDouble().Should().Be(7);
        json.GetProperty("probabilityOfLoss").GetDouble().Should().Be(.4);
        json.GetProperty("expectedFinalValue").GetDouble().Should().Be(101);
        json.GetProperty("pathsSample").GetArrayLength().Should().Be(1);
        engine.SimulationCalls.Should().Be(1); // seeded request bypasses cache by default and calls Python; output shape remains legacy

        var unseeded = await client.PostAsJsonAsync("/api/v1/simulation/run", new { tickers = new[] { "AAA" }, weights = new[] { 1m }, num_simulations = 100 });
        unseeded.StatusCode.Should().Be(HttpStatusCode.OK);
        engine.SimulationCalls.Should().Be(1); // unseeded cache hit does not call Python

        var defaults = await client.GetAsync("/api/v1/simulation/defaults");
        var defaultsBody = await defaults.Content.ReadFromJsonAsync<JsonElement>();
        defaultsBody.GetProperty("numSimulations").GetInt32().Should().Be(10_000);
        defaultsBody.GetProperty("maxSimulations").GetInt32().Should().Be(100_000);
        defaultsBody.GetProperty("timeHorizon").GetInt32().Should().Be(1);
        defaultsBody.GetProperty("confidenceLevel").GetDecimal().Should().Be(.95m);

        var methods = await client.GetAsync("/api/v1/risk/methods");
        var methodsBody = await methods.Content.ReadFromJsonAsync<JsonElement>();
        methodsBody.GetProperty("methods").EnumerateArray().Select(m => m.GetProperty("id").GetString()).Should().Equal(["historical", "parametric", "monte_carlo"]);
    }

    [Fact]
    public async Task Permission_denied_cross_tenant_invalid_and_cache_failure_are_safe_and_cross_tenant_does_not_use_cache()
    {
        var cache = new ApiCache();
        var permissions = Permissions(allow: false);
        var portfolios = PortfolioRepository(portfolio: false);
        using var deniedClient = CreateClient(cache, new ApiEngine(), permissions, portfolios);
        var denied = await deniedClient.PostAsJsonAsync("/api/v1/risk/metrics", new { tickers = new[] { "AAA" }, weights = new[] { 1m } });
        await AssertSafeProblem(denied, HttpStatusCode.Forbidden);
        cache.Keys.Should().BeEmpty();

        permissions.HasPermissionAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
        var portfolioId = Guid.NewGuid();
        portfolios.FindAsync(portfolioId, _organizationId, Arg.Any<CancellationToken>()).Returns((Portfolio?)null); // cross-tenant returns no tenant row
        var crossTenant = await deniedClient.PostAsJsonAsync("/api/v1/risk/metrics", new { tickers = new[] { "AAA" }, weights = new[] { 1m }, portfolio_id = portfolioId });
        await AssertSafeProblem(crossTenant, HttpStatusCode.NotFound);
        cache.Keys.Should().BeEmpty();

        var invalid = await deniedClient.PostAsJsonAsync("/api/v1/simulation/run", new { tickers = new[] { "AAA" }, weights = new[] { 1m }, confidence_level = .89m });
        await AssertSafeProblem(invalid, HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Cache_failure_falls_back_to_calculation_and_output_remains_complete()
    {
        var cache = new ApiCache { ThrowInfrastructure = true };
        var engine = new ApiEngine();
        using var client = CreateClient(cache, engine, Permissions(allow: true), PortfolioRepository(portfolio: false));
        var response = await client.PostAsJsonAsync("/api/v1/risk/metrics", new { tickers = new[] { "AAA" }, weights = new[] { 1m } });
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        engine.RiskCalls.Should().Be(1); // app-level cache infrastructure fallback; output not truncated
    }

    private static async Task AssertSafeProblem(HttpResponseMessage response, HttpStatusCode status)
    {
        response.StatusCode.Should().Be(status, await response.Content.ReadAsStringAsync());
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        problem.GetProperty("correlationId").ValueKind.Should().Be(JsonValueKind.String);
        problem.GetProperty("traceId").ValueKind.Should().Be(JsonValueKind.String);
        problem.GetProperty("errorCode").ValueKind.Should().Be(JsonValueKind.String);
        var raw = problem.GetRawText();
        raw.Should().NotContain("super-secret").And.NotContain("ConnectionString").And.NotContain("JWT").And.NotContain("StackTrace");
    }

    private static IPermissionService Permissions(bool allow)
    {
        var permissions = Substitute.For<IPermissionService>();
        permissions.HasPermissionAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(allow);
        permissions.GetPermissionsAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(PermissionConstants.All);
        permissions.GetRolesAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns([RoleNames.OrganizationOwner]);
        permissions.IsActiveMemberAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(allow);
        return permissions;
    }

    private static IPortfolioRepository PortfolioRepository(bool portfolio)
    {
        var repository = Substitute.For<IPortfolioRepository>();
        if (portfolio) repository.FindAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((Portfolio?)null);
        return repository;
    }

    private HttpClient CreateClient(ApiCache cache, ApiEngine engine, IPermissionService permissions, IPortfolioRepository portfolios)
    {
        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.IsAuthenticated.Returns(true);
        currentUser.UserId.Returns(_actorUserId);
        currentUser.OrganizationId.Returns(_organizationId);
        currentUser.SecurityStamp.Returns("security-stamp");
        currentUser.SessionId.Returns(Guid.NewGuid());
        var tenant = Substitute.For<ITenantContext>();
        tenant.OrganizationId.Returns(_organizationId);
        tenant.IsSystemContext.Returns(false);
        var session = Substitute.For<ISessionValidator>();
        session.ValidateAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns(true);

        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(web => web.ConfigureServices(services =>
        {
            services.RemoveAll<ICacheService>(); services.AddSingleton<ICacheService>(cache);
            services.RemoveAll<IRiskCalculationEngine>(); services.AddSingleton<IRiskCalculationEngine>(engine);
            services.RemoveAll<IRiskCalculationRepository>(); services.AddSingleton<IRiskCalculationRepository, ApiRiskCalculationRepository>();
            services.RemoveAll<IRiskMarketDataProvider>(); services.AddSingleton<IRiskMarketDataProvider, ApiMarketData>();
            services.RemoveAll<IPortfolioRepository>(); services.AddSingleton(portfolios);
            services.RemoveAll<IPermissionService>(); services.AddSingleton(permissions);
            services.RemoveAll<ISessionValidator>(); services.AddSingleton(session);
            services.RemoveAll<ICurrentUser>(); services.AddSingleton(currentUser);
            services.RemoveAll<ITenantContext>(); services.AddSingleton(tenant);
            services.RemoveAll<ICurrentTenant>(); services.AddSingleton(Substitute.For<ICurrentTenant>());
        }));

        var client = factory.CreateClient();
        var tokens = factory.Services.GetRequiredService<ITokenService>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.CreateAccessToken(new AccessTokenRequest(
            _actorUserId, _organizationId, "cache@example.com", "security-stamp", [RoleNames.OrganizationOwner], PermissionConstants.All, Guid.NewGuid(), DateTimeOffset.UtcNow)).Value);
        return client;
    }

    private sealed class ApiMarketData : IRiskMarketDataProvider
    {
        public Task<RiskMarketDataSnapshot> GetPriceHistoryAsync(IReadOnlyList<string> tickers, int lookbackDays, CancellationToken cancellationToken = default) =>
            Task.FromResult(new RiskMarketDataSnapshot([new RiskPriceSeries("AAA", ["2024-12-30", "2024-12-31"], [100, 101])], "daily_prices", "2024-12-31", false));
    }

    private sealed class ApiEngine : IRiskCalculationEngine
    {
        public int RiskCalls { get; private set; }
        public int SimulationCalls { get; private set; }

        public Task<RiskCalculationEngineResponse> CalculateRiskAsync(RiskCalculationEngineRequest request, CancellationToken cancellationToken = default)
        {
            RiskCalls++;
            return Task.FromResult(new RiskCalculationEngineResponse(new RiskEngineMetadata(request.Base.RequestId, request.Base.CorrelationId, CacheKeyBuilder.EngineVersion, CacheKeyBuilder.CalculationVersion, "NONE", 12, [], []), .01, 100, .02, 200, .1, .2, 1.1, 1.2, .3, [[1d]], ["AAA"]));
        }

        public Task<SimulationEngineResponse> RunMonteCarloAsync(SimulationEngineRequest request, CancellationToken cancellationToken = default)
        {
            SimulationCalls++;
            return Task.FromResult(new SimulationEngineResponse(new RiskEngineMetadata(request.Base.RequestId, request.Base.CorrelationId, CacheKeyBuilder.EngineVersion, CacheKeyBuilder.CalculationVersion, CacheKeyBuilder.SimulationModel, 12, [], []), new PercentileResult(95, 96, 98, 100, 102, 104, 105), 5, 7, .4, 101, [[100d, 101d]], request.RandomSeed ?? 0, 100_000, request.NumSimulations, request.TimeHorizon));
        }
    }

    private sealed class ApiCache : ICacheService
    {
        public bool HitRisk { get; set; }
        public bool HitSimulation { get; set; }
        public bool ThrowInfrastructure { get; set; }
        public List<string> Keys { get; } = [];

        public Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default) => Task.FromResult<T?>(default);
        public Task SetAsync<T>(string key, T value, TimeSpan ttl, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RemoveAsync(string key, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task InvalidatePortfolioAsync(Guid organizationId, Guid portfolioId, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<T?> GetOrCreateAsync<T>(string key, TimeSpan ttl, Func<CancellationToken, Task<T?>> factory, CancellationToken cancellationToken = default)
        {
            Keys.Add(key);
            if (ThrowInfrastructure) return Task.FromException<T?>(new InvalidOperationException("cache infrastructure super-secret ConnectionString")); // never raw output/log
            if (HitRisk && typeof(T) == typeof(RiskCalculationEngineResponse))
            {
                object value = new RiskCalculationEngineResponse(new RiskEngineMetadata("cached", "corr", CacheKeyBuilder.EngineVersion, CacheKeyBuilder.CalculationVersion, "NONE", 12, ["cached"], []), .01, 100, .02, 200, .1, .2, 1.1, 1.2, .3, [[1d]], ["AAA"]);
                return Task.FromResult((T?)value);
            }
            if (HitSimulation && typeof(T) == typeof(SimulationEngineResponse))
            {
                var simulationHit = new SimulationEngineResponse(new RiskEngineMetadata("cached", "corr", CacheKeyBuilder.EngineVersion, CacheKeyBuilder.CalculationVersion, CacheKeyBuilder.SimulationModel, 12, [], []), new PercentileResult(95, 96, 98, 100, 102, 104, 105), 5, 7, .4, 101, [[100d, 101d]], 0, 100_000, 100, 30);
                return Task.FromResult((T?)(object)simulationHit);
            }
            return factory(cancellationToken);
        }
    }

    private sealed class ApiRiskCalculationRepository : IRiskCalculationRepository
    {
        public RiskCalculation Add(RiskCalculation calculation) => calculation;
        public void AddSimulationResult(PortfolioRisk.Domain.SimulationResult result) { }
        public void AddAudit(PortfolioRisk.Domain.Identity.AuditEvent auditEvent) { }
        public Task<RiskCalculation?> FindAsync(Guid id, Guid organizationId, CancellationToken cancellationToken = default) => Task.FromResult<RiskCalculation?>(null);
        public Task<List<RiskCalculation>> ListAsync(Guid organizationId, CancellationToken cancellationToken = default) => Task.FromResult(new List<RiskCalculation>());
        public Task SaveChangesAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
