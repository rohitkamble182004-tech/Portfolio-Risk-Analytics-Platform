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
using PortfolioRisk.Application.PortfolioManagement;
using PortfolioRisk.Application.RiskOrchestration;
using PortfolioRisk.Domain;
using PortfolioRisk.Domain.Identity;
using Xunit;

using DomainSimulationResult = PortfolioRisk.Domain.SimulationResult;

namespace PortfolioRisk.Api.IntegrationTests;

public sealed class Phase4bRiskOrchestrationApiTests
{
    private readonly Guid _organizationId = Guid.NewGuid();
    private readonly Guid _actorUserId = Guid.NewGuid();

    [Fact]
    public async Task Risk_metrics_route_accepts_legacy_snake_case_and_camel_case_output_case_tenant_safe_and_monte_carlo_dispatch()
    {
        var repository = new FakeRiskCalculationRepository();
        var engine = new FakeRiskEngine();
        var permissions = Permissions(allow: true);
        using var client = CreateClient(repository, engine, permissions);
        var injectedOrganization = Guid.NewGuid();
        var correlation = "phase4b-risk-correlation";
        client.DefaultRequestHeaders.Add("X-Correlation-ID", correlation);

        var response = await client.PostAsJsonAsync("/api/v1/risk/metrics", new
        {
            tickers = new[] { "AAA" },
            weights = new[] { 1m },
            portfolio_value = 125_000m,
            confidence_level = .95m,
            time_horizon = 5,
            lookback_days = 120,
            method = "monte_carlo",
            portfolio_id = (Guid?)null,
            organization_id = injectedOrganization, // ignored; verified tenant context only
            organizationId = injectedOrganization,
            tenant_id = injectedOrganization,
            user_id = injectedOrganization,
            userId = injectedOrganization,
            roles = new[] { "OrganizationOwner" },
            permissions = PermissionConstants.All,
            risk_free_rate = .99m, // FastAPI would not expose this; orchestration pins legacy .05
            minimum_acceptable_return = .99m,
        });

        var responseBody = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, responseBody);
        var json = JsonDocument.Parse(responseBody).RootElement;
        Required(json, "var");
        Required(json, "cvar");
        Required(json, "sharpeRatio");
        Required(json, "sortinoRatio");
        Required(json, "maxDrawdown");
        Required(json, "annualizedReturn");
        Required(json, "annualizedVolatility");
        Required(json, "beta");
        Required(json, "correlationMatrix");
        Required(json, "tickers");
        json.EnumerateObject().Select(p => p.Name).Should().NotContain(["sharpe_ratio", "sortino_ratio", "max_drawdown", "annualized_return", "annualized_volatility", "correlation_matrix"]);

        var varBlock = Required(json, "var");
        Required(varBlock, "varPct").GetDouble().Should().Be(.01);
        Required(varBlock, "varDollar").GetDouble().Should().Be(100);
        Required(varBlock, "confidenceLevel").GetDecimal().Should().Be(.95m);
        Required(varBlock, "timeHorizon").GetInt32().Should().Be(5);
        Required(varBlock, "method").GetString().Should().Be("monte_carlo");
        var cvarBlock = Required(json, "cvar");
        Required(cvarBlock, "cvarPct").GetDouble().Should().Be(.02);
        Required(cvarBlock, "cvarDollar").GetDouble().Should().Be(200);
        Required(json, "correlationMatrix").GetArrayLength().Should().Be(1);
        Required(json, "tickers").EnumerateArray().Single().GetString().Should().Be("AAA");

        var captured = engine.CalculateRequests.Single();
        captured.Method.Should().Be("monte_carlo"); // retained legacy historical VaR/CVaR fallback; Python decides it
        captured.Base.OrganizationId.Should().Be(_organizationId.ToString());
        captured.Base.PortfolioId.Should().NotBe(injectedOrganization.ToString());
        captured.Base.RiskFreeRate.Should().Be(.05);
        captured.Base.MinimumAcceptableReturn.Should().Be(.05);
        captured.Base.CalculationVersion.Should().Be("legacy-python-1");
        var persisted = repository.Calculations.Single(c => c.CalculationType == "risk_metrics");
        persisted.OrganizationId.Should().Be(_organizationId);
        persisted.InitiatingUserId.Should().Be(_actorUserId);
        persisted.PortfolioValue.Should().Be(125_000m);
        persisted.CorrelationId.Should().Be(correlation);
        repository.AuditEvents.Should().Contain(a => a.Action == RiskAuditActions.RiskCalculationRequested && a.OrganizationId == _organizationId);
        repository.AuditEvents.Should().Contain(a => a.Action == RiskAuditActions.RiskCalculationCompleted && a.OrganizationId == _organizationId);
        repository.AuditEvents.Should().OnlyContain(a => !(a.PayloadJson ?? string.Empty).Contains("super-secret", StringComparison.OrdinalIgnoreCase));
        await permissions.Received().HasPermissionAsync(_actorUserId, _organizationId, PermissionConstants.RiskCalculate, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Risk_methods_returns_legacy_catalogue_camelCase_and_requires_risk_calculate_permission()
    {
        var repository = new FakeRiskCalculationRepository();
        var engine = new FakeRiskEngine();
        var permissions = Permissions(allow: true);
        using var client = CreateClient(repository, engine, permissions);

        var response = await client.GetAsync("/api/v1/risk/methods");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        var methods = Required(json, "methods").EnumerateArray().ToList();
        methods.Select(m => Required(m, "id").GetString()).Should().Equal(["historical", "parametric", "monte_carlo"]);
        methods.Select(m => Required(m, "description").GetString()).Should().Equal([
            "Historical simulation – uses empirical returns",
            "Delta-normal with EWMA covariance",
            "Monte Carlo simulation",
        ]);
        await permissions.Received().HasPermissionAsync(_actorUserId, _organizationId, PermissionConstants.RiskCalculate, Arg.Any<CancellationToken>());

        permissions.HasPermissionAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(false);
        permissions.ClearReceivedCalls();
        var denied = await client.GetAsync("/api/v1/risk/methods");
        denied.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await AssertProblemDetails(denied, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Simulation_run_preserves_legacy_shape_snake_case_and_camelCase_seed_zero_and_actual_seed_and_no_silent_synthetic()
    {
        var repository = new FakeRiskCalculationRepository();
        var engine = new FakeRiskEngine();
        var permissions = Permissions(allow: true);
        using var client = CreateClient(repository, engine, permissions);

        var response = await client.PostAsJsonAsync("/api/v1/simulation/run", new
        {
            tickers = new[] { "AAA" },
            weights = new[] { 1m },
            portfolio_value = 100_000m,
            num_simulations = 100,
            time_horizon = 30,
            lookback_days = 120,
            confidence_level = .90m,
            random_seed = 0, // explicit zero is not absent
            organizationId = Guid.NewGuid(), // ignored
            userId = Guid.NewGuid(), // ignored
        });

        var responseBody = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, responseBody);
        var json = JsonDocument.Parse(responseBody).RootElement;
        Required(json, "numSimulations").GetInt32().Should().Be(100);
        Required(json, "timeHorizon").GetInt32().Should().Be(30);
        Required(json, "initialValue").GetDouble().Should().Be(100_000);
        Required(json, "finalValues").GetProperty("p5").GetDouble().Should().Be(95_000);
        Required(json, "finalValues").GetProperty("p10").GetDouble().Should().Be(96_000);
        Required(json, "finalValues").GetProperty("p25").GetDouble().Should().Be(98_000);
        Required(json, "finalValues").GetProperty("p50").GetDouble().Should().Be(100_000);
        Required(json, "finalValues").GetProperty("p75").GetDouble().Should().Be(102_000);
        Required(json, "finalValues").GetProperty("p90").GetDouble().Should().Be(104_000);
        Required(json, "finalValues").GetProperty("p95").GetDouble().Should().Be(105_000);
        Required(json, "varDollar").GetDouble().Should().Be(5_000);
        Required(json, "cvarDollar").GetDouble().Should().Be(7_000);
        Required(json, "probabilityOfLoss").GetDouble().Should().Be(.42);
        Required(json, "expectedFinalValue").GetDouble().Should().Be(100_500);
        Required(json, "pathsSample").GetArrayLength().Should().Be(1);
        json.EnumerateObject().Select(p => p.Name).Should().NotContain(["num_simulations", "time_horizon", "initial_value", "final_values", "var_dollar", "cvar_dollar", "probability_of_loss", "expected_final_value", "paths_sample"]);

        var captured = engine.SimulationRequests.Single();
        captured.RandomSeed.HasValue.Should().BeTrue();
        captured.RandomSeed!.Value.Should().Be(0);
        captured.NumSimulations.Should().Be(100);
        captured.TimeHorizon.Should().Be(30);
        captured.ConfidenceLevel.Should().Be(.90);
        captured.SimulationModel.Should().Be("CORRELATED_ARITHMETIC_NORMAL_V1");
        captured.Base.MarketDataIsSynthetic.Should().BeFalse();
        var persisted = repository.Calculations.Single(c => c.CalculationType == "simulation");
        persisted.RandomSeed.Should().Be(0); // Fake returns actual seed 0
        persisted.Method.Should().Be("monte_carlo");
        persisted.CalculationVersion.Should().Be("legacy-python-1");
        persisted.SimulationModel.Should().Be("CORRELATED_ARITHMETIC_NORMAL_V1");
        persisted.MarketDataIsSynthetic.Should().BeFalse();
        persisted.MarketDataSource.Should().Be("daily_prices");
        persisted.MarketDataAsOfReference.Should().Be("2024-12-31");
        repository.SimulationResults.Should().ContainSingle(s => s.ActualRandomSeed == 0 && s.OrganizationId == _organizationId);
        repository.AuditEvents.Select(a => a.Action).Should().Contain([RiskAuditActions.SimulationRequested, RiskAuditActions.SimulationCompleted]);
        await permissions.Received().HasPermissionAsync(_actorUserId, _organizationId, PermissionConstants.SimulationRun, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Simulation_random_seed_absent_and_explicit_null_are_distinct_from_zero_and_camelCase_dto_names_work()
    {
        async Task<int?> Run(object? randomSeed, bool includeProperty)
        {
            var repository = new FakeRiskCalculationRepository();
            var engine = new FakeRiskEngine();
            using var client = CreateClient(repository, engine, Permissions(allow: true));
            var body = new Dictionary<string, object?>
            {
                ["tickers"] = new[] { "AAA" },
                ["weights"] = new[] { 1m },
                ["portfolioValue"] = 100_000m,
                ["numSimulations"] = 100,
                ["timeHorizon"] = 1,
                ["lookbackDays"] = 252,
                ["confidenceLevel"] = .95m,
            };
            if (includeProperty) body["randomSeed"] = randomSeed;
            var response = await client.PostAsJsonAsync("/api/v1/simulation/run", body);
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            return engine.SimulationRequests.Single().RandomSeed;
        }

        (await Run(null, includeProperty: false)).Should().BeNull();
        (await Run(null, includeProperty: true)).Should().BeNull();
        (await Run(0, includeProperty: true)).Should().Be(0);
        (await Run(123, includeProperty: true)).Should().Be(123);
    }

    [Fact]
    public async Task Simulation_defaults_returns_legacy_configured_shape_and_permission_is_required()
    {
        var permissions = Permissions(allow: true);
        using var client = CreateClient(new FakeRiskCalculationRepository(), new FakeRiskEngine(), permissions);

        var response = await client.GetAsync("/api/v1/simulation/defaults");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Required(json, "numSimulations").GetInt32().Should().Be(10_000);
        Required(json, "maxSimulations").GetInt32().Should().Be(100_000);
        Required(json, "timeHorizon").GetInt32().Should().Be(1); // simulation POST time_horizon itself defaults separately to 252
        Required(json, "confidenceLevel").GetDecimal().Should().Be(.95m);
        json.EnumerateObject().Select(p => p.Name).Should().NotContain(["num_simulations", "max_simulations", "time_horizon", "confidence_level"]);
        await permissions.Received().HasPermissionAsync(_actorUserId, _organizationId, PermissionConstants.SimulationRun, Arg.Any<CancellationToken>());

        permissions.HasPermissionAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(false);
        var denied = await client.GetAsync("/api/v1/simulation/defaults");
        denied.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Validation_ProblemDetails_safe_correlation_and_traceability_failed_events_are_returned_without_sensitive_payloads()
    {
        var repository = new FakeRiskCalculationRepository();
        using var client = CreateClient(repository, new FakeRiskEngine(), Permissions(allow: true));
        client.DefaultRequestHeaders.Add("X-Correlation-ID", "corr-4b-validation");

        var badConfidence = await client.PostAsJsonAsync("/api/v1/risk/metrics", new { tickers = new[] { "AAA" }, weights = new[] { 1m }, confidence_level = .89m, method = "historical" });
        await AssertProblemDetails(badConfidence, HttpStatusCode.UnprocessableEntity, "corr-4b-validation");
        var badConfidenceBody = await badConfidence.Content.ReadAsStringAsync();
        badConfidenceBody.Should().Contain("validationErrors");
        badConfidenceBody.Should().NotContain("super-secret").And.NotContain("ConnectionString").And.NotContain("StackTrace");

        var mismatched = await client.PostAsJsonAsync("/api/v1/simulation/run", new { tickers = new[] { "AAA" }, weights = new[] { 1m, 2m }, random_seed = 0 });
        await AssertProblemDetails(mismatched, HttpStatusCode.UnprocessableEntity, "corr-4b-validation");

        var unknownMethod = await client.PostAsJsonAsync("/api/v1/risk/metrics", new { tickers = new[] { "AAA" }, weights = new[] { 1m }, method = "not_supported" });
        await AssertProblemDetails(unknownMethod, HttpStatusCode.UnprocessableEntity, "corr-4b-validation");

        var badSimulation = await client.PostAsJsonAsync("/api/v1/simulation/run", new { tickers = new[] { "AAA" }, weights = new[] { 1m }, num_simulations = 99, random_seed = -1 });
        await AssertProblemDetails(badSimulation, HttpStatusCode.UnprocessableEntity, "corr-4b-validation");

        repository.Calculations.Where(c => c.CalculationType == "risk_metrics").Should().Contain(c => c.Status == RiskCalculationStatuses.Failed && c.FailureCode == "validation_error");
        repository.Calculations.Where(c => c.CalculationType == "simulation").Should().OnlyContain(c => c.Status == RiskCalculationStatuses.Failed && c.FailureCode == "validation_error");
        repository.AuditEvents.Select(a => a.Action).Should().Contain(RiskAuditActions.RiskCalculationFailed);
        repository.AuditEvents.Select(a => a.Action).Should().Contain(RiskAuditActions.SimulationFailed);
        repository.AuditEvents.Should().NotContain(a => (a.PayloadJson ?? string.Empty).Contains("super-secret", StringComparison.OrdinalIgnoreCase));
    }

    private static JsonElement Required(JsonElement element, string name)
    {
        element.TryGetProperty(name, out var value).Should().BeTrue($"missing JSON property {name}; body was {element.GetRawText()}");
        return value;
    }

    private static async Task AssertProblemDetails(HttpResponseMessage response, HttpStatusCode expectedStatus, string? correlationId = null)
    {
        response.StatusCode.Should().Be(expectedStatus, await response.Content.ReadAsStringAsync());
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Required(problem, "type").ValueKind.Should().Be(JsonValueKind.String);
        Required(problem, "title").ValueKind.Should().Be(JsonValueKind.String);
        Required(problem, "status").GetInt32().Should().Be((int)expectedStatus);
        Required(problem, "detail").ValueKind.Should().Be(JsonValueKind.String);
        Required(problem, "instance").ValueKind.Should().Be(JsonValueKind.String);
        Required(problem, "errorCode").ValueKind.Should().Be(JsonValueKind.String);
        Required(problem, "correlationId").GetString().Should().NotBeNullOrWhiteSpace();
        if (correlationId is not null) Required(problem, "correlationId").GetString().Should().Be(correlationId);
        Required(problem, "traceId").ValueKind.Should().Be(JsonValueKind.String);
        var raw = problem.GetRawText();
        raw.Should().NotContain("super-secret").And.NotContain("ConnectionString").And.NotContain("StackTrace");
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

    private HttpClient CreateClient(FakeRiskCalculationRepository repository, FakeRiskEngine engine, IPermissionService permissions)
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

        var portfolioRepository = Substitute.For<IPortfolioRepository>();

        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(web =>
        {
            web.ConfigureServices(services =>
            {
                services.RemoveAll<IRiskCalculationRepository>();
                services.AddSingleton<IRiskCalculationRepository>(repository);
                services.RemoveAll<IRiskCalculationEngine>();
                services.AddSingleton<IRiskCalculationEngine>(engine);
                services.RemoveAll<IRiskMarketDataProvider>();
                services.AddSingleton<IRiskMarketDataProvider, FakeMarketDataProvider>();
                services.RemoveAll<IPortfolioRepository>();
                services.AddSingleton(portfolioRepository);
                services.RemoveAll<IPermissionService>();
                services.AddSingleton(permissions);
                services.RemoveAll<ISessionValidator>();
                services.AddSingleton(session);
                services.RemoveAll<ICurrentUser>();
                services.AddSingleton(currentUser);
                services.RemoveAll<ITenantContext>();
                services.AddSingleton(tenant);
                services.RemoveAll<ICurrentTenant>();
                services.AddSingleton(Substitute.For<ICurrentTenant>());
            });
        });

        var client = factory.CreateClient();
        var tokenService = factory.Services.GetRequiredService<ITokenService>();
        var accessToken = tokenService.CreateAccessToken(new AccessTokenRequest(
            _actorUserId,
            _organizationId,
            "phase4b@example.com",
            "security-stamp",
            [RoleNames.OrganizationOwner],
            PermissionConstants.All,
            Guid.NewGuid(),
            DateTimeOffset.UtcNow)).Value;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    private sealed class FakeMarketDataProvider : IRiskMarketDataProvider
    {
        public Task<RiskMarketDataSnapshot> GetPriceHistoryAsync(IReadOnlyList<string> tickers, int lookbackDays, CancellationToken cancellationToken = default) =>
            Task.FromResult(new RiskMarketDataSnapshot(
                [new RiskPriceSeries("AAA", ["2024-12-30", "2024-12-31"], [100, 101])],
                "daily_prices",
                "2024-12-31",
                IsSynthetic: false));
    }

    private sealed class FakeRiskEngine : IRiskCalculationEngine
    {
        public List<RiskCalculationEngineRequest> CalculateRequests { get; } = [];
        public List<SimulationEngineRequest> SimulationRequests { get; } = [];

        public Task<RiskCalculationEngineResponse> CalculateRiskAsync(RiskCalculationEngineRequest request, CancellationToken cancellationToken = default)
        {
            CalculateRequests.Add(request);
            return Task.FromResult(new RiskCalculationEngineResponse(
                new RiskEngineMetadata(request.Base.RequestId, request.Base.CorrelationId, "1.0.0-phase2", "legacy-python-1", "NONE", 1, [], []),
                .01, 100, .02, 200, .1, .2, 1.1, 1.2, .3, [[1d]], ["AAA"]));
        }

        public Task<SimulationEngineResponse> RunMonteCarloAsync(SimulationEngineRequest request, CancellationToken cancellationToken = default)
        {
            SimulationRequests.Add(request);
            return Task.FromResult(new SimulationEngineResponse(
                new RiskEngineMetadata(request.Base.RequestId, request.Base.CorrelationId, "1.0.0-phase2", "legacy-python-1", "CORRELATED_ARITHMETIC_NORMAL_V1", 1, ["simulation_model=CORRELATED_ARITHMETIC_NORMAL_V1; not conventional lognormal GBM"], []),
                new PercentileResult(95_000, 96_000, 98_000, 100_000, 102_000, 104_000, 105_000),
                5_000, 7_000, .42, 100_500, [[100_000d, 100_500d]], request.RandomSeed ?? 0, 100_000, request.NumSimulations, request.TimeHorizon));
        }
    }

    private sealed class FakeRiskCalculationRepository : IRiskCalculationRepository
    {
        public List<RiskCalculation> Calculations { get; } = [];
        public List<DomainSimulationResult> SimulationResults { get; } = [];
        public List<AuditEvent> AuditEvents { get; } = [];

        public RiskCalculation Add(RiskCalculation calculation)
        {
            Calculations.Add(calculation);
            return calculation;
        }

        public void AddSimulationResult(DomainSimulationResult result) => SimulationResults.Add(result);
        public void AddAudit(AuditEvent auditEvent) => AuditEvents.Add(auditEvent);
        public Task<RiskCalculation?> FindAsync(Guid id, Guid organizationId, CancellationToken cancellationToken = default) => Task.FromResult<RiskCalculation?>(null);
        public Task<List<RiskCalculation>> ListAsync(Guid organizationId, CancellationToken cancellationToken = default) => Task.FromResult(Calculations.Where(c => c.OrganizationId == organizationId).ToList());
        public Task SaveChangesAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
