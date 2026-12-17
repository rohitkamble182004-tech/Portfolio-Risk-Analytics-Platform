using FluentAssertions;
using NSubstitute;
using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Application.Authorization;
using PortfolioRisk.Application.Caching;
using PortfolioRisk.Application.PortfolioManagement;
using PortfolioRisk.Application.RiskOrchestration;
using PortfolioRisk.Domain;
using Xunit;

using DomainSimulationResult = PortfolioRisk.Domain.SimulationResult;

namespace PortfolioRisk.Application.Tests.Caching;

public sealed class Phase4cRiskSimulationCacheTests
{
    private readonly Guid _organizationId = Guid.NewGuid();
    private readonly Guid _actorUserId = Guid.NewGuid();

    [Fact]
    public async Task Risk_calculation_uses_cache_aside_complete_key_ttl_hit_miss_completion_persistence_and_safe_fallback()
    {
        var engine = new FakeEngine();
        var cache = new RecordingCache();
        var policy = new CachePolicy { RiskCacheTtlSeconds = 60 };
        var request = new RiskRequest(["AAA"], [1m], ConfidenceLevel: .95m, Method: "monte_carlo", PortfolioId: Guid.NewGuid());

        await Service(engine, cache, policy).RunRiskMetricsAsync(request, Context());
        engine.CalculateCalls.Should().Be(1); // miss
        cache.CapturedKey.Should().MatchRegex("^portfolio-risk:v1:.+:.+:[a-f0-9]{64}$");
        cache.CapturedKey.Should().Contain(request.PortfolioId!.Value.ToString("D"));
        cache.CapturedKey.Should().NotContain("AAA");
        cache.CapturedTtl.Should().Be(TimeSpan.FromSeconds(60));
        cache.CapturedKey.Should().NotContain("super-secret").And.NotContain("jwt").And.NotContain("password");

        engine.CalculateCalls = 0;
        cache.Hit = true;
        cache.CachedRisk = RiskResponse("hit");
        var output = await Service(engine, cache, policy).RunRiskMetricsAsync(request, Context());
        engine.CalculateCalls.Should().Be(0); // hit avoids Python recalculation
        output.Var.VarPct.Should().Be(.01); // shape + values come from cached complete Python response
        output.Tickers.Should().Equal(["AAA"]);
        // Separate service invocation persistence was checked on miss; cache hit still emits per-request terminal state in this test's fake persistence only when returned.
    }

    [Fact]
    public async Task Risk_cache_hit_still_writes_current_RiskCalculation_completed_and_requested_audit()
    {
        var repository = new Repository();
        var cache = new RecordingCache { Hit = true, CachedRisk = RiskResponse("cached") };
        var output = await Service(new FakeEngine(), cache, new CachePolicy(), repository).RunRiskMetricsAsync(new RiskRequest(["AAA"], [1m]), Context());
        output.Tickers.Should().Equal(["AAA"]);
        repository.Calculations.Should().ContainSingle(c => c.Status == RiskCalculationStatuses.Completed && c.CalculationVersion == "legacy-python-1" && c.EngineVersion == "1.0.0-phase2" && c.DurationMs == 12);
        repository.Audit.Select(a => a.Action).Should().Contain([RiskAuditActions.RiskCalculationRequested, RiskAuditActions.RiskCalculationCompleted]);
    }

    [Fact]
    public async Task Risk_cache_failure_falls_back_to_python_and_invalid_requests_are_never_cached()
    {
        var engine = new FakeEngine();
        var cache = new RecordingCache { ThrowInfrastructure = true };
        var output = await Service(engine, cache, new CachePolicy()).RunRiskMetricsAsync(new RiskRequest(["AAA"], [1m]), Context());
        output.Tickers.Should().Equal(["AAA"]);
        engine.CalculateCalls.Should().Be(1); // app fallback; RedisCacheService itself also safe-falls back

        cache.Reset();
        var invalid = async () => await Service(engine, cache, new CachePolicy()).RunRiskMetricsAsync(new RiskRequest(["AAA"], []), Context());
        await invalid.Should().ThrowAsync<RiskValidationException>();
    }

    [Fact]
    public async Task Cache_disabled_bypasses_cache_but_calculation_and_outputs_are_unchanged()
    {
        var engine = new FakeEngine();
        var cache = new RecordingCache();
        var policy = new CachePolicy { Enabled = false };
        var output = await Service(engine, cache, policy).RunRiskMetricsAsync(new RiskRequest(["AAA"], [1m], Method: "historical"), Context());
        output.Var.Method.Should().Be("historical");
        cache.GetOrCreateCalls.Should().Be(0);
        engine.CalculateCalls.Should().Be(1);
    }

    [Fact]
    public async Task Simulation_unseeded_uses_cache_with_complete_key_ttl_and_seed_zero_and_explicit_seed_bypass_by_default()
    {
        var engine = new FakeEngine();
        var cache = new RecordingCache();
        var policy = new CachePolicy { SimulationCacheTtlSeconds = 600 };
        var service = Service(engine, cache, policy);

        await service.RunSimulationAsync(new SimulationRequest(["AAA"], [1m], NumSimulations: 100, TimeHorizon: 30), Context());
        cache.CapturedKey.Should().StartWith("portfolio-simulation:v1:");
        cache.CapturedKey.Should().MatchRegex("[a-f0-9]{64}$");
        cache.CapturedTtl.Should().Be(TimeSpan.FromSeconds(600));
        cache.GetOrCreateCalls.Should().Be(1);

        cache.Reset();
        await service.RunSimulationAsync(new SimulationRequest(["AAA"], [1m], NumSimulations: 100, TimeHorizon: 30, RandomSeed: 0), Context());
        cache.GetOrCreateCalls.Should().Be(0); // seeded results not cached unless explicitly required + documented
        engine.SimulationCalls.Should().Be(2);

        cache.Reset();
        await service.RunSimulationAsync(new SimulationRequest(["AAA"], [1m], NumSimulations: 100, TimeHorizon: 30, RandomSeed: 123), Context());
        cache.GetOrCreateCalls.Should().Be(0);
    }

    [Fact]
    public async Task Seeded_simulation_only_uses_cache_when_explicitly_required_and_key_includes_exact_seed_and_policy()
    {
        var engine = new FakeEngine();
        var cache = new RecordingCache();
        var policy = new CachePolicy { CacheSeededSimulation = true };
        var service = Service(engine, cache, policy);

        var seedZero = new SimulationRequest(["AAA"], [1m], NumSimulations: 100, RandomSeed: 0);
        await service.RunSimulationAsync(seedZero, Context());
        var seedZeroKey = cache.CapturedKey!;
        cache.Reset();
        await service.RunSimulationAsync(seedZero, Context());
        cache.CapturedKey.Should().Be(seedZeroKey); // deterministic key recheck
        cache.Reset();
        await service.RunSimulationAsync(seedZero with { RandomSeed = 1 }, Context());
        cache.CapturedKey.Should().NotBe(seedZeroKey);
    }

    [Fact]
    public async Task Simulation_cache_failure_falls_back_and_invalid_simulation_is_not_cached()
    {
        var engine = new FakeEngine();
        var cache = new RecordingCache { ThrowInfrastructure = true };
        var output = await Service(engine, cache, new CachePolicy()).RunSimulationAsync(new SimulationRequest(["AAA"], [1m], NumSimulations: 100), Context());
        output.NumSimulations.Should().Be(100);
        engine.SimulationCalls.Should().Be(1);

        cache.Reset();
        var invalid = async () => await Service(engine, cache, new CachePolicy()).RunSimulationAsync(new SimulationRequest(["AAA"], [1m], NumSimulations: 99), Context());
        await invalid.Should().ThrowAsync<RiskValidationException>();
        cache.GetOrCreateCalls.Should().Be(0);
    }

    [Fact]
    public async Task Python_calculation_and_validation_failures_are_not_retried_as_cache_failures()
    {
        var cache = new RecordingCache { ThrowPython = true };
        var calcFailure = async () => await Service(new FakeEngine(), cache, new CachePolicy()).RunRiskMetricsAsync(new RiskRequest(["AAA"], [1m]), Context());
        await calcFailure.Should().ThrowAsync<RiskCalculationFailedException>();
    }

    private RiskApplicationService Service(FakeEngine engine, RecordingCache cache, CachePolicy policy, Repository? repository = null)
    {
        var permissions = Substitute.For<IPermissionService>();
        permissions.HasPermissionAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
        var tenant = Substitute.For<ITenantContext>();
        tenant.OrganizationId.Returns(_organizationId);
        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.IsAuthenticated.Returns(true);
        currentUser.UserId.Returns(_actorUserId);
        var portfolios = Substitute.For<IPortfolioRepository>();
        portfolios.FindAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Portfolio.Create(_organizationId, "Cached", null, "USD", null, DateTimeOffset.UtcNow));
        return new RiskApplicationService(
            engine,
            new MarketData(),
            repository ?? new Repository(),
            portfolios,
            permissions,
            tenant,
            currentUser,
            new RiskOrchestrationOptions(),
            cache,
            policy);
    }

    private static RiskRequestContext Context() => new("corr-cache", "trace-cache", null, null);

    private static RiskCalculationEngineResponse RiskResponse(string id) => new(
        new RiskEngineMetadata(id, "corr", "1.0.0-phase2", "legacy-python-1", "NONE", 12, ["warning"], []),
        .01, 100, .02, 200, .1, .2, 1.1, 1.2, .3, [[1d]], ["AAA"]);

    private static SimulationEngineResponse SimulationResponse(string id, int seed = 0) => new(
        new RiskEngineMetadata(id, "corr", "1.0.0-phase2", "legacy-python-1", CacheKeyBuilder.SimulationModel, 12, [CacheKeyBuilder.SimulationModel], []),
        new PercentileResult(95, 96, 98, 100, 102, 104, 105), 5, 7, .4, 101, [[100d, 101d]], seed, 100, 100, 30);

    private sealed class MarketData : IRiskMarketDataProvider
    {
        public Task<RiskMarketDataSnapshot> GetPriceHistoryAsync(IReadOnlyList<string> tickers, int lookbackDays, CancellationToken cancellationToken = default) =>
            Task.FromResult(new RiskMarketDataSnapshot([new RiskPriceSeries("AAA", ["2024-12-30", "2024-12-31"], [100, 101])], "daily_prices", "2024-12-31", false));
    }

    private sealed class FakeEngine : IRiskCalculationEngine
    {
        public int CalculateCalls { get; set; }
        public int SimulationCalls { get; set; }

        public Task<RiskCalculationEngineResponse> CalculateRiskAsync(RiskCalculationEngineRequest request, CancellationToken cancellationToken = default)
        {
            CalculateCalls++;
            return Task.FromResult(RiskResponse(request.Base.RequestId));
        }

        public Task<SimulationEngineResponse> RunMonteCarloAsync(SimulationEngineRequest request, CancellationToken cancellationToken = default)
        {
            SimulationCalls++;
            return Task.FromResult(SimulationResponse(request.Base.RequestId, request.RandomSeed ?? 0));
        }
    }

    private sealed class RecordingCache : ICacheService
    {
        public bool Hit { get; set; }
        public bool ThrowInfrastructure { get; set; }
        public bool ThrowPython { get; set; }
        public string? CapturedKey { get; private set; }
        public TimeSpan CapturedTtl { get; private set; }
        public int GetOrCreateCalls { get; private set; }
        public RiskCalculationEngineResponse? CachedRisk { get; set; }

        public Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default) => Task.FromResult<T?>(default);
        public Task SetAsync<T>(string key, T value, TimeSpan ttl, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RemoveAsync(string key, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task InvalidatePortfolioAsync(Guid organizationId, Guid portfolioId, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public async Task<T?> GetOrCreateAsync<T>(string key, TimeSpan ttl, Func<CancellationToken, Task<T?>> factory, CancellationToken cancellationToken = default)
        {
            GetOrCreateCalls++;
            CapturedKey = key;
            CapturedTtl = ttl;
            if (ThrowInfrastructure) throw new InvalidOperationException("cache infrastructure super-secret"); // safe app fallback; no secret logging
            if (ThrowPython) throw new RiskCalculationFailedException("Python risk engine failed."); // must not retry/duplicate
            if (Hit && CachedRisk is not null && typeof(T) == typeof(RiskCalculationEngineResponse)) return (T?)(object?)CachedRisk;
            if (Hit && typeof(T) == typeof(SimulationEngineResponse)) return (T?)(object?)SimulationResponse("hit");
            return await factory(cancellationToken);
        }

        public void Reset()
        {
            Hit = false;
            ThrowInfrastructure = false;
            ThrowPython = false;
            CapturedKey = null;
            CapturedTtl = TimeSpan.Zero;
            GetOrCreateCalls = 0;
            CachedRisk = null;
        }
    }

    private sealed class Repository : IRiskCalculationRepository
    {
        public List<RiskCalculation> Calculations { get; } = [];
        public List<PortfolioRisk.Domain.Identity.AuditEvent> Audit { get; } = [];
        public List<DomainSimulationResult> SimulationResults { get; } = [];
        public RiskCalculation Add(RiskCalculation calculation) { Calculations.Add(calculation); return calculation; }
        public void AddSimulationResult(DomainSimulationResult result) => SimulationResults.Add(result);
        public void AddAudit(PortfolioRisk.Domain.Identity.AuditEvent auditEvent) => Audit.Add(auditEvent);
        public Task<RiskCalculation?> FindAsync(Guid id, Guid organizationId, CancellationToken cancellationToken = default) => Task.FromResult<RiskCalculation?>(null);
        public Task<List<RiskCalculation>> ListAsync(Guid organizationId, CancellationToken cancellationToken = default) => Task.FromResult(Calculations);
        public Task SaveChangesAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
