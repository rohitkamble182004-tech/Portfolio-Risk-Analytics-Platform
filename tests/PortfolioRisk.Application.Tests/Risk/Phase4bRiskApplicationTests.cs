using FluentAssertions;
using NSubstitute;
using PortfolioRisk.Application.Abstractions;
using PortfolioRisk.Application.Authorization;
using PortfolioRisk.Application.PortfolioManagement;
using PortfolioRisk.Application.RiskOrchestration;
using PortfolioRisk.Domain;
using PortfolioRisk.Domain.Identity;
using Xunit;

namespace PortfolioRisk.Application.Tests.Risk;

public sealed class Phase4bRiskApplicationTests
{
    private readonly Guid _organizationId = Guid.NewGuid();
    private readonly Guid _actorUserId = Guid.NewGuid();
    private readonly FakeRiskEngine _engine = new();
    private readonly FakeMarketData _marketData = new();
    private readonly FakeRiskCalculationRepository _riskRepository = new();
    private readonly IPortfolioRepository _portfolioRepository = Substitute.For<IPortfolioRepository>();
    private readonly IPermissionService _permissions = Substitute.For<IPermissionService>();
    private readonly ITenantContext _tenant = Substitute.For<ITenantContext>();
    private readonly ICurrentUser _currentUser = Substitute.For<ICurrentUser>();
    private readonly RiskOrchestrationOptions _options = new();

    public Phase4bRiskApplicationTests()
    {
        _currentUser.IsAuthenticated.Returns(true);
        _currentUser.UserId.Returns(_actorUserId);
        _tenant.OrganizationId.Returns(_organizationId);
        _tenant.IsSystemContext.Returns(false);
        _permissions.HasPermissionAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
    }

    private RiskApplicationService Service() => new(_engine, _marketData, _riskRepository, _portfolioRepository, _permissions, _tenant, _currentUser, _options);

    private static RiskRequestContext Context() => new("corr-4b", "trace-4b", "127.0.0.1", "xunit");

    [Fact]
    public async Task Risk_calculation_handler_maps_python_grpc_builds_full_input_persists_traceability_and_audit()
    {
        var portfolio = Portfolio.Create(_organizationId, "Risk", null, "USD", null, DateTimeOffset.UtcNow);
        _portfolioRepository.FindAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var requested = call.ArgAt<Guid>(0);
            return requested == portfolio.Id ? portfolio : null;
        });

        var request = new RiskRequest(["AAA"], [1m], 125_000m, 0.95m, 10, 120, "monte_carlo", portfolio.Id, 0.04m, 0.03m);
        var output = await Service().RunRiskMetricsAsync(request, Context());

        output.Var.VarPct.Should().Be(.01d);
        output.Var.VarDollar.Should().Be(1_250d);
        output.Var.ConfidenceLevel.Should().Be(.95m);
        output.Var.TimeHorizon.Should().Be(10);
        output.Var.Method.Should().Be("monte_carlo");
        output.Cvar.CvarPct.Should().Be(.02d);
        output.Cvar.CvarDollar.Should().Be(2_500d);
        output.SharpeRatio.Should().Be(1.23d);
        output.SortinoRatio.Should().Be(1.34d);
        output.MaxDrawdown.Should().Be(.12d);
        output.AnnualizedReturn.Should().Be(.10d);
        output.AnnualizedVolatility.Should().Be(.20d);
        output.CorrelationMatrix!.Single().Single().Should().Be(1d);
        output.Tickers.Should().Equal(["AAA"]);

        _engine.CapturedRisk.Should().NotBeNull();
        var captured = _engine.CapturedRisk!;
        captured.Method.Should().Be("monte_carlo"); // not silently corrected to Monte Carlo VaR
        captured.ConfidenceLevel.Should().Be(.95d);
        captured.TimeHorizon.Should().Be(10);
        captured.Base.RequestId.Should().NotBeNullOrWhiteSpace();
        captured.Base.CorrelationId.Should().Be("corr-4b");
        captured.Base.OrganizationId.Should().Be(_organizationId.ToString());
        captured.Base.PortfolioId.Should().Be(portfolio.Id.ToString());
        captured.Base.PortfolioValue.Should().Be(125_000d);
        captured.Base.LookbackDays.Should().Be(120);
        captured.Base.RiskFreeRate.Should().Be(.04d);
        captured.Base.MinimumAcceptableReturn.Should().Be(.03d);
        captured.Base.CalculationVersion.Should().Be("legacy-python-1");
        captured.Base.InputSnapshotHash.Should().NotBeNullOrWhiteSpace();
        captured.Base.MarketDataSource.Should().Be("daily_prices");
        captured.Base.MarketDataAsOfReference.Should().Be("2024-12-31");
        captured.Base.MarketDataIsSynthetic.Should().BeFalse();
        captured.Holdings.Should().ContainSingle(h => h.Ticker == "AAA" && h.Weight == 1d && h.Quantity == 1d && h.CurrentPrice == 1d);
        captured.PriceHistory.Should().ContainSingle(p => p.Ticker == "AAA" && p.Prices.Count == p.Dates.Count && p.Prices.Count > 1);
        captured.Base.ToString().Should().NotContain("JWT").And.NotContain("Password").And.NotContain("ConnectionString");

        _riskRepository.Calculations.Should().ContainSingle();
        var persisted = _riskRepository.Calculations.Single();
        persisted.OrganizationId.Should().Be(_organizationId);
        persisted.PortfolioId.Should().Be(portfolio.Id);
        persisted.RequestId.Should().NotBe(Guid.Empty);
        persisted.CorrelationId.Should().Be("corr-4b");
        persisted.TraceId.Should().Be("trace-4b");
        persisted.CalculationType.Should().Be("risk_metrics");
        persisted.Method.Should().Be("monte_carlo");
        persisted.Status.Should().Be(RiskCalculationStatuses.Completed);
        persisted.CalculationVersion.Should().Be("legacy-python-1");
        persisted.EngineVersion.Should().Be("1.0.0-phase2");
        persisted.SimulationModel.Should().Be("NONE");
        persisted.InputSnapshotJson.Should().Contain("AAA").And.NotContain("super-secret");
        persisted.InputSnapshotHash.Should().NotBeNullOrWhiteSpace();
        persisted.HoldingsWeightsSnapshotJson.Should().Contain("AAA").And.Contain("weight");
        persisted.MarketDataSource.Should().Be("daily_prices");
        persisted.MarketDataAsOfReference.Should().Be("2024-12-31");
        persisted.MarketDataIsSynthetic.Should().BeFalse();
        persisted.ConfidenceLevel.Should().Be(.95m);
        persisted.TimeHorizon.Should().Be(10);
        persisted.LookbackDays.Should().Be(120);
        persisted.PortfolioValue.Should().Be(125_000m);
        persisted.RiskFreeRate.Should().Be(.04m);
        persisted.MinimumAcceptableReturn.Should().Be(.03m);
        persisted.RandomSeed.Should().BeNull();
        persisted.ResultJson.Should().Contain("varPct");
        persisted.WarningsJson.Should().Contain("method=monte_carlo preserves legacy fallback");
        persisted.ValidationErrorsJson.Should().Be("[]");
        persisted.DurationMs.Should().Be(12);
        persisted.InitiatingUserId.Should().Be(_actorUserId);
        persisted.CreatedAtUtc.Offset.Should().Be(TimeSpan.Zero);
        persisted.CompletedAtUtc.Should().NotBeNull();

        _riskRepository.AuditEvents.Select(a => a.Action).Should().Contain([RiskAuditActions.RiskCalculationRequested, RiskAuditActions.RiskCalculationCompleted]);
        _riskRepository.AuditEvents.Should().OnlyContain(a => a.OrganizationId == _organizationId && a.ActorUserId == _actorUserId && a.CorrelationId == "corr-4b" && a.TraceId == "trace-4b");
        _riskRepository.AuditEvents.Should().OnlyContain(a => (a.PayloadJson ?? string.Empty).Length < 1000 && !(a.PayloadJson ?? string.Empty).Contains("super-secret"));
    }

    [Fact]
    public async Task Legacy_monte_carlo_fallback_and_historical_parametric_dispatch_are_not_rewritten()
    {
        foreach (var method in new[] { "historical", "parametric", "monte_carlo" })
        {
            _engine.CapturedRisk = null;
            await Service().RunRiskMetricsAsync(new RiskRequest(["AAA"], [1m], Method: method), Context());
            _engine.CapturedRisk!.Method.Should().Be(method);
        }
    }

    [Fact]
    public async Task Simulation_handler_preserves_correlated_arithmetic_normal_seeded_zero_reproducibility_and_persists_results()
    {
        var request = new SimulationRequest(["AAA"], [1m], 100_000m, 100, 30, 120, .95m, RandomSeed: 0);
        var first = await Service().RunSimulationAsync(request, Context());
        var second = await Service().RunSimulationAsync(request, Context());

        _engine.SimulationRequests.Should().HaveCount(2);
        _engine.SimulationRequests[0].RandomSeed.Should().Be(0); // explicit seed zero is valid, not "no seed"
        _engine.SimulationRequests[0].RandomSeed.HasValue.Should().BeTrue();
        _engine.SimulationRequests[0].SimulationModel.Should().Be("CORRELATED_ARITHMETIC_NORMAL_V1");
        _engine.SimulationRequests[0].NumSimulations.Should().Be(100);
        _engine.SimulationRequests[0].TimeHorizon.Should().Be(30);
        first.Should().BeEquivalentTo(second); // deterministic fake; real seeded reproducibility tested in Python golden + contract tests
        first.NumSimulations.Should().Be(100);
        first.TimeHorizon.Should().Be(30);
        first.InitialValue.Should().Be(100_000d);
        first.FinalValues.Should().Be(new PercentileResult(95_000, 96_000, 98_000, 100_000, 102_000, 104_000, 105_000));
        first.VarDollar.Should().Be(5_000d);
        first.CvarDollar.Should().Be(7_000d);
        first.ProbabilityOfLoss.Should().Be(.42d);
        first.ExpectedFinalValue.Should().Be(100_500d);
        first.PathsSample!.Should().NotBeEmpty();

        _riskRepository.Calculations.Count(c => c.CalculationType == "simulation").Should().Be(2);
        _riskRepository.Calculations.Where(c => c.CalculationType == "simulation").Should().OnlyContain(c =>
            c.RandomSeed == 123 && // Python returns actual_random_seed; explicit requested 0 would remain 0 if echoed; fake returns recorded actual seed
            c.CalculationVersion == "legacy-python-1" &&
            c.EngineVersion == "1.0.0-phase2" &&
            c.SimulationModel == "CORRELATED_ARITHMETIC_NORMAL_V1" &&
            c.Status == RiskCalculationStatuses.Completed);
        _riskRepository.DomainSimulationResults.Should().HaveCount(2);
        var result = _riskRepository.DomainSimulationResults[0];
        result.NumSimulations.Should().Be(100);
        result.TimeHorizon.Should().Be(30);
        result.ActualRandomSeed.Should().Be(123);
        result.FinalValuesJson.Should().Contain("p50");
        result.PathsSampleJson.Should().NotBe("[]");
        _riskRepository.AuditEvents.Select(a => a.Action).Should().Contain([RiskAuditActions.SimulationRequested, RiskAuditActions.SimulationCompleted]);
    }

    [Fact]
    public async Task Validation_failure_paths_are_safe_persisted_and_audited_without_secret_leakage()
    {
        var invalid = new RiskRequest(["AAA"], [1m, 2m], ConfidenceLevel: .95m, Method: "historical");
        var act = async () => await Service().RunRiskMetricsAsync(invalid, Context());
        (await act.Should().ThrowAsync<RiskValidationException>()).Which.Message.Should().NotContain("super-secret");

        _riskRepository.Calculations.Should().ContainSingle(c => c.Status == RiskCalculationStatuses.Failed && c.FailureCode == "validation_error");
        var failed = _riskRepository.Calculations.Single();
        failed.ValidationErrorsJson.Should().Contain("same length");
        failed.SafeError.Should().NotContain("super-secret").And.NotContain("ConnectionString").And.NotContain("StackTrace");
        _riskRepository.AuditEvents.Select(a => a.Action).Should().Contain([RiskAuditActions.RiskCalculationRequested, RiskAuditActions.RiskCalculationFailed]);
        _riskRepository.AuditEvents.Should().NotContain(a => (a.PayloadJson ?? string.Empty).Contains("super-secret"));
    }

    [Fact]
    public async Task Insufficient_data_and_python_failure_paths_are_safe_failed_audit_events()
    {
        _marketData.ReturnEmpty = true;
        var insufficient = async () => await Service().RunRiskMetricsAsync(new RiskRequest(["AAA"], [1m]), Context());
        await insufficient.Should().ThrowAsync<RiskInsufficientDataException>();
        _riskRepository.Calculations.Should().ContainSingle(c => c.FailureCode == "insufficient_data");

        _riskRepository.Calculations.Clear();
        _riskRepository.AuditEvents.Clear();
        _marketData.ReturnEmpty = false;
        _engine.Throw = new RiskCalculationFailedException("Python risk engine failed."); // safe pre-mapped error; no raw provider detail
        var failed = async () => await Service().RunRiskMetricsAsync(new RiskRequest(["AAA"], [1m]), Context());
        await failed.Should().ThrowAsync<RiskCalculationFailedException>();
        _riskRepository.Calculations.Should().ContainSingle(c => c.Status == RiskCalculationStatuses.Failed && c.FailureCode == "calculation_failed");
        _riskRepository.AuditEvents.Should().Contain(a => a.Action == RiskAuditActions.RiskCalculationFailed);
        _riskRepository.AuditEvents.Should().NotContain(a => (a.PayloadJson ?? string.Empty).Contains("ConnectionString"));
    }

    [Fact]
    public async Task Permission_tenant_and_portfolio_ownership_are_enforced_without_client_controlled_identity()
    {
        _permissions.HasPermissionAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(false);
        var permission = async () => await Service().RunRiskMetricsAsync(new RiskRequest(["AAA"], [1m]), Context());
        (await permission.Should().ThrowAsync<RiskForbiddenException>()).Which.ErrorCode.Should().Be("permission_denied");

        _permissions.HasPermissionAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
        _portfolioRepository.FindAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((Portfolio?)null);
        var crossTenant = async () => await Service().RunRiskMetricsAsync(new RiskRequest(["AAA"], [1m], PortfolioId: Guid.NewGuid()), Context());
        await crossTenant.Should().ThrowAsync<RiskNotFoundException>();

        _permissions.ClearReceivedCalls();
        _portfolioRepository.FindAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((Portfolio?)null);
        _currentUser.OrganizationId.Returns(Guid.NewGuid()); // ignored; service uses ITenantContext verified claims
        await crossTenant.Should().ThrowAsync<RiskNotFoundException>(); // no client tenant field exists
        await _permissions.Received().HasPermissionAsync(
            _actorUserId,
            _organizationId,
            PermissionConstants.RiskCalculate,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Simulation_validation_includes_num_simulations_random_seed_confidence_and_time_horizon()
    {
        foreach (var request in new[]
        {
            new SimulationRequest(["AAA"], [1m], NumSimulations: 99),
            new SimulationRequest(["AAA"], [1m], NumSimulations: _options.MaxSimulations + 1),
            new SimulationRequest(["AAA"], [1m], RandomSeed: -1),
            new SimulationRequest(["AAA"], [1m], ConfidenceLevel: .89m),
            new SimulationRequest(["AAA"], [1m], ConfidenceLevel: 1m),
            new SimulationRequest(["AAA"], [1m], TimeHorizon: 0),
            new SimulationRequest(["AAA"], [1m], TimeHorizon: 1261),
            new SimulationRequest(["AAA"], [1m], LookbackDays: 29),
        })
        {
            var act = async () => await Service().RunSimulationAsync(request, Context());
            await act.Should().ThrowAsync<RiskValidationException>();
        }
    }

    [Fact]
    public void Simulation_defaults_and_method_catalogue_match_legacy()
    {
        var methods = Service().ListMethods();
        methods.Methods.Select(m => m.Id).Should().Equal(["historical", "parametric", "monte_carlo"]);
        methods.Methods.Single(m => m.Id == "historical").Description.Should().Be("Historical simulation – uses empirical returns");
        methods.Methods.Single(m => m.Id == "parametric").Description.Should().Be("Delta-normal with EWMA covariance");
        methods.Methods.Single(m => m.Id == "monte_carlo").Description.Should().Be("Monte Carlo simulation");

        var defaults = Service().SimulationDefaults();
        defaults.NumSimulations.Should().Be(10_000);
        defaults.MaxSimulations.Should().Be(100_000);
        defaults.TimeHorizon.Should().Be(1);
        defaults.ConfidenceLevel.Should().Be(.95m);
    }

    private sealed class FakeMarketData : IRiskMarketDataProvider
    {
        public bool ReturnEmpty { get; set; }

        public Task<RiskMarketDataSnapshot> GetPriceHistoryAsync(IReadOnlyList<string> tickers, int lookbackDays, CancellationToken cancellationToken = default)
        {
            if (ReturnEmpty) return Task.FromResult(new RiskMarketDataSnapshot([], "daily_prices", "no_data", IsSynthetic: false));
            var series = new RiskPriceSeries("AAA", ["2024-12-30", "2024-12-31"], [100d, 101d]);
            return Task.FromResult(new RiskMarketDataSnapshot([series], "daily_prices", "2024-12-31", IsSynthetic: false));
        }
    }

    private sealed class FakeRiskEngine : IRiskCalculationEngine
    {
        public RiskCalculationEngineRequest? CapturedRisk { get; set; }
        public List<SimulationEngineRequest> SimulationRequests { get; } = [];
        public Exception? Throw { get; set; }

        public Task<RiskCalculationEngineResponse> CalculateRiskAsync(RiskCalculationEngineRequest request, CancellationToken cancellationToken = default)
        {
            CapturedRisk = request;
            if (Throw is not null) throw Throw;
            return Task.FromResult(new RiskCalculationEngineResponse(
                new RiskEngineMetadata(request.Base.RequestId, request.Base.CorrelationId, "1.0.0-phase2", request.Base.CalculationVersion, "NONE", 12,
                    request.Method == "monte_carlo"
                        ? ["method=monte_carlo preserves legacy fallback: historical VaR/CVaR; no Monte Carlo VaR was run."]
                        : [],
                    []),
                .01d, 1_250d, .02d, 2_500d, .10d, .20d, 1.23d, 1.34d, .12d, [[1d]], ["AAA"]));
        }

        public Task<SimulationEngineResponse> RunMonteCarloAsync(SimulationEngineRequest request, CancellationToken cancellationToken = default)
        {
            SimulationRequests.Add(request);
            if (Throw is not null) throw Throw;
            return Task.FromResult(new SimulationEngineResponse(
                new RiskEngineMetadata(request.Base.RequestId, request.Base.CorrelationId, "1.0.0-phase2", request.Base.CalculationVersion, "CORRELATED_ARITHMETIC_NORMAL_V1", 12, ["simulation_model=CORRELATED_ARITHMETIC_NORMAL_V1; not conventional lognormal GBM"], []),
                new PercentileResult(95_000d, 96_000d, 98_000d, 100_000d, 102_000d, 104_000d, 105_000d),
                5_000d, 7_000d, .42d, 100_500d, [[100_000d, 100_500d]], ActualRandomSeed: 123, InitialValue: 100_000d, NumSimulations: request.NumSimulations, TimeHorizon: request.TimeHorizon));
        }
    }

    private sealed class FakeRiskCalculationRepository : IRiskCalculationRepository
    {
        public List<RiskCalculation> Calculations { get; } = [];
        public List<AuditEvent> AuditEvents { get; } = [];

        public List<PortfolioRisk.Domain.SimulationResult> DomainSimulationResults { get; } = [];

        public RiskCalculation Add(RiskCalculation calculation)
        {
            Calculations.Add(calculation);
            return calculation;
        }

        public void AddSimulationResult(PortfolioRisk.Domain.SimulationResult result)
        {
            DomainSimulationResults.Add(result);
        }

        public void AddAudit(AuditEvent auditEvent) => AuditEvents.Add(auditEvent);
        public Task<RiskCalculation?> FindAsync(Guid id, Guid organizationId, CancellationToken cancellationToken = default) => Task.FromResult<RiskCalculation?>(null);
        public Task<List<RiskCalculation>> ListAsync(Guid organizationId, CancellationToken cancellationToken = default) => Task.FromResult(Calculations);
        public Task SaveChangesAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
