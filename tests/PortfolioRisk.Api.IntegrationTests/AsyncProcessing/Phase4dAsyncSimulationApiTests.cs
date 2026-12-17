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
using PortfolioRisk.Application.AsyncProcessing;
using PortfolioRisk.Application.Authentication;
using PortfolioRisk.Application.Authorization;
using PortfolioRisk.Application.Caching;
using PortfolioRisk.Application.PortfolioManagement;
using PortfolioRisk.Application.RiskOrchestration;
using PortfolioRisk.Domain;
using PortfolioRisk.Domain.AsyncProcessing;
using PortfolioRisk.Domain.Identity;
using Xunit;

namespace PortfolioRisk.Api.IntegrationTests.AsyncProcessing;

public sealed class Phase4dAsyncSimulationApiTests
{
    private readonly Guid _organizationId = Guid.NewGuid();
    private readonly Guid _actorUserId = Guid.NewGuid();

    [Fact]
    public async Task Async_simulation_POST_returns_202_status_result_idempotency_correlation_and_safe_ProblemDetails()
    {
        var repo = new FakeRepository(); var permissions = Permissions(allow: true); var portfolios = Portfolios();
        using var client = CreateClient(repo, permissions, portfolios); var correlation = "corr-4d-api"; client.DefaultRequestHeaders.Add("X-Correlation-ID", correlation);
        var portfolioId = Guid.NewGuid(); var path = $"/api/v1/portfolios/{portfolioId:D}/simulations";

        var createRequest = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(ValidBody()) };
        createRequest.Headers.TryAddWithoutValidation("Idempotency-Key", "repeat-4d");
        var create = await client.SendAsync(createRequest); var createText = await create.Content.ReadAsStringAsync();
        create.StatusCode.Should().Be(HttpStatusCode.Accepted, createText);
        var created = JsonDocument.Parse(createText).RootElement;
        var id = created.GetProperty("simulationId").GetGuid(); id.Should().NotBe(Guid.Empty);
        created.GetProperty("jobId").GetGuid().Should().Be(id);
        created.GetProperty("portfolioId").GetGuid().Should().Be(portfolioId); // verified path, not body
        created.GetProperty("status").GetString().Should().Be(SimulationJobStatuses.Queued);
        created.GetProperty("statusUrl").GetString().Should().Be($"/api/v1/simulations/{id:D}/status");
        created.GetProperty("resultUrl").GetString().Should().Be($"/api/v1/simulations/{id:D}");
        created.GetProperty("correlationId").GetString().Should().Be(correlation); created.GetProperty("traceId").ValueKind.Should().Be(JsonValueKind.String); created.GetProperty("requestId").GetGuid().Should().NotBe(Guid.Empty);
        created.GetProperty("idempotencyKey").GetString().Should().Be("repeat-4d"); created.GetProperty("createdAtUtc").ValueKind.Should().Be(JsonValueKind.String); created.GetProperty("updatedAtUtc").ValueKind.Should().Be(JsonValueKind.String);

        var statusResponse = await client.GetAsync(created.GetProperty("statusUrl").GetString()); var statusText = await statusResponse.Content.ReadAsStringAsync(); statusResponse.StatusCode.Should().Be(HttpStatusCode.OK, statusText);
        var status = JsonDocument.Parse(statusText).RootElement; status.GetProperty("simulationId").GetGuid().Should().Be(id); status.GetProperty("status").GetString().Should().Be(SimulationJobStatuses.Queued); status.GetProperty("attemptCount").GetInt32().Should().Be(0); status.GetProperty("maxAttempts").GetInt32().Should().BeGreaterThan(0); status.GetProperty("correlationId").GetString().Should().Be(correlation);

        var resultResponse = await client.GetAsync(created.GetProperty("resultUrl").GetString()); var resultText = await resultResponse.Content.ReadAsStringAsync(); resultResponse.StatusCode.Should().Be(HttpStatusCode.OK, resultText);
        var result = JsonDocument.Parse(resultText).RootElement; result.GetProperty("simulationId").GetGuid().Should().Be(id); result.GetProperty("status").GetString().Should().Be(SimulationJobStatuses.Queued); result.GetProperty("result").ValueKind.Should().Be(JsonValueKind.Null); result.GetProperty("failureCode").ValueKind.Should().Be(JsonValueKind.Null); result.GetProperty("safeError").ValueKind.Should().Be(JsonValueKind.Null);

        var replay = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(ValidBody()) }; replay.Headers.TryAddWithoutValidation("Idempotency-Key", "repeat-4d");
        var replayResponse = await client.SendAsync(replay); replayResponse.StatusCode.Should().Be(HttpStatusCode.Accepted);
        var replayBody = await replayResponse.Content.ReadFromJsonAsync<JsonElement>(); replayBody.GetProperty("simulationId").GetGuid().Should().Be(id); replayBody.GetProperty("idempotencyReplay").GetBoolean().Should().BeTrue();
        repo.Jobs.Count.Should().Be(1); repo.Outbox.Count.Should().Be(1); repo.Idempotency.Count.Should().Be(1); repo.Audit.Count(a => a.Action == "simulation.job.created").Should().Be(1);

        var conflict = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(ValidBody() with { NumSimulations = 101 }) }; conflict.Headers.TryAddWithoutValidation("Idempotency-Key", "repeat-4d");
        await AssertProblem(await client.SendAsync(conflict), HttpStatusCode.Conflict, "idempotency_conflict", correlation);
    }

    [Fact]
    public async Task Invalid_permission_cross_tenant_missing_and_validation_are_safe_and_do_not_write()
    {
        var repo = new FakeRepository(); var permissions = Permissions(allow: true); var portfolios = Portfolios(); using var client = CreateClient(repo, permissions, portfolios); client.DefaultRequestHeaders.Add("X-Correlation-ID", "corr-denied");
        var invalid = await client.PostAsJsonAsync($"/api/v1/portfolios/{Guid.NewGuid():D}/simulations", ValidBody() with { ConfidenceLevel = .89m });
        await AssertProblem(invalid, HttpStatusCode.UnprocessableEntity, "validation_error", "corr-denied"); repo.Jobs.Should().BeEmpty(); repo.Outbox.Should().BeEmpty(); repo.Idempotency.Should().BeEmpty(); repo.Audit.Should().BeEmpty();

        permissions.HasPermissionAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(false);
        await AssertProblem(await client.PostAsJsonAsync($"/api/v1/portfolios/{Guid.NewGuid():D}/simulations", ValidBody()), HttpStatusCode.Forbidden, "permission_denied", "corr-denied");
        permissions.HasPermissionAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
        portfolios.FindAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((Portfolio?)null); // missing + cross-tenant hidden
        await AssertProblem(await client.PostAsJsonAsync($"/api/v1/portfolios/{Guid.NewGuid():D}/simulations", ValidBody()), HttpStatusCode.NotFound, "not_found", "corr-denied");
        await AssertProblem(await client.GetAsync($"/api/v1/simulations/{Guid.NewGuid():D}/status"), HttpStatusCode.NotFound, "not_found", "corr-denied");
    }

    [Fact]
    public async Task Injected_client_controlled_tenant_user_role_permission_and_portfolio_fields_cannot_override_verified_context()
    {
        var repo = new FakeRepository(); using var client = CreateClient(repo, Permissions(allow: true), Portfolios()); var injected = Guid.NewGuid(); var pathPortfolio = Guid.NewGuid();
        var raw = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["tickers"] = new[] { "AAA" }, ["weights"] = new[] { 1m }, ["numSimulations"] = 100, ["portfolioId"] = injected, ["portfolio_id"] = injected,
            ["organizationId"] = injected, ["organization_id"] = injected, ["tenantId"] = injected, ["tenant_id"] = injected, ["userId"] = injected, ["user_id"] = injected,
            ["initiatingUserId"] = injected, ["roles"] = new[] { "OrganizationOwner" }, ["permissions"] = PermissionConstants.All, ["organization"] = injected, ["user"] = injected, ["actor"] = injected,
        });
        var content = new StringContent(raw, System.Text.Encoding.UTF8, "application/json"); var response = await client.PostAsync($"/api/v1/portfolios/{pathPortfolio:D}/simulations", content); var body = await response.Content.ReadAsStringAsync(); response.StatusCode.Should().Be(HttpStatusCode.Accepted, body);

        var job = repo.Jobs.Single(); job.OrganizationId.Should().Be(_organizationId); job.PortfolioId.Should().Be(pathPortfolio); job.InitiatingUserId.Should().Be(_actorUserId); job.PortfolioId.Should().NotBe(injected);
        var outboxPayload = repo.Outbox.Single().PayloadJson; outboxPayload.Should().Contain($"\"portfolioId\":\"{pathPortfolio:D}\""); outboxPayload.Should().NotContain("jwt").And.NotContain("secret");
    }

    [Fact]
    public async Task Legacy_synchronous_simulation_and_defaults_remain_compatible_and_async_routes_do_not_shadow_them()
    {
        using var client = CreateClient(new FakeRepository(), Permissions(allow: true), Portfolios());
        (await client.GetAsync("/api/v1/simulation/defaults")).StatusCode.Should().Be(HttpStatusCode.OK);
        var post = await client.PostAsJsonAsync("/api/v1/simulation/run", ValidBody()); var postBody = await post.Content.ReadAsStringAsync(); post.StatusCode.Should().Be(HttpStatusCode.OK, postBody);
        var json = JsonDocument.Parse(postBody).RootElement; json.GetProperty("numSimulations").GetInt32().Should().Be(100); json.GetProperty("timeHorizon").GetInt32().Should().Be(30); json.GetProperty("finalValues").GetProperty("p50").GetDouble().Should().Be(100); json.GetProperty("varDollar").GetDouble().Should().Be(1); json.GetProperty("cvarDollar").GetDouble().Should().Be(1); json.GetProperty("pathsSample").ValueKind.Should().Be(JsonValueKind.Array); // complete output checked Phase4B
    }

    private static SimulationRequest ValidBody(Guid? portfolioId = null) => new(["AAA"], [1m], NumSimulations: 100, TimeHorizon: 30, LookbackDays: 30, ConfidenceLevel: .95m, RandomSeed: 0, PortfolioId: portfolioId);

    private static async Task AssertProblem(HttpResponseMessage response, HttpStatusCode status, string errorCode, string correlationId)
    {
        response.StatusCode.Should().Be(status, await response.Content.ReadAsStringAsync()); response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(); problem.GetProperty("status").GetInt32().Should().Be((int)status); problem.GetProperty("errorCode").GetString().Should().Be(errorCode); problem.GetProperty("correlationId").GetString().Should().Be(correlationId); problem.GetProperty("traceId").ValueKind.Should().Be(JsonValueKind.String);
        problem.GetProperty("title").ValueKind.Should().Be(JsonValueKind.String); problem.GetProperty("detail").ValueKind.Should().Be(JsonValueKind.String); problem.GetProperty("instance").ValueKind.Should().Be(JsonValueKind.String); problem.GetProperty("type").ValueKind.Should().Be(JsonValueKind.String); problem.GetRawText().Should().NotContain("super-secret").And.NotContain("ConnectionString").And.NotContain("StackTrace");
    }

    private static IPermissionService Permissions(bool allow)
    {
        var p = Substitute.For<IPermissionService>(); p.HasPermissionAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(allow); p.IsActiveMemberAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(allow); p.GetPermissionsAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(PermissionConstants.All); p.GetRolesAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns([RoleNames.OrganizationOwner]); return p;
    }

    private static IPortfolioRepository Portfolios() => Substitute.For<IPortfolioRepository>();

    private HttpClient CreateClient(FakeRepository repo, IPermissionService permissions, IPortfolioRepository portfolios)
    {
        portfolios.FindAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(call => Portfolio.Create(call.ArgAt<Guid>(1), "Async", null, "USD", null, DateTimeOffset.UtcNow));
        var currentUser = Substitute.For<ICurrentUser>(); currentUser.IsAuthenticated.Returns(true); currentUser.UserId.Returns(_actorUserId); currentUser.OrganizationId.Returns(_organizationId); currentUser.SecurityStamp.Returns("x"); currentUser.SessionId.Returns(Guid.NewGuid());
        var tenant = Substitute.For<ITenantContext>(); tenant.OrganizationId.Returns(_organizationId); tenant.IsSystemContext.Returns(false); var session = Substitute.For<ISessionValidator>(); session.ValidateAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns(true);

        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(web => web.ConfigureServices(services =>
        {
            services.RemoveAll<ISimulationJobRepository>(); services.AddSingleton<ISimulationJobRepository>(repo); services.RemoveAll<IPortfolioRepository>(); services.AddSingleton(portfolios); services.RemoveAll<IPermissionService>(); services.AddSingleton(permissions); services.RemoveAll<ISessionValidator>(); services.AddSingleton(session); services.RemoveAll<ICurrentUser>(); services.AddSingleton(currentUser); services.RemoveAll<ITenantContext>(); services.AddSingleton(tenant); services.RemoveAll<ICurrentTenant>(); services.AddSingleton(Substitute.For<ICurrentTenant>());
            services.RemoveAll<ICacheService>(); services.AddSingleton<ICacheService, NoopCacheService>();
            services.RemoveAll<IRiskCalculationRepository>(); services.AddSingleton<IRiskCalculationRepository, ApiRiskCalculationRepository>(); services.RemoveAll<IRiskCalculationEngine>(); services.AddSingleton<IRiskCalculationEngine, ApiRiskEngine>(); services.RemoveAll<IRiskMarketDataProvider>(); services.AddSingleton<IRiskMarketDataProvider, ApiMarketData>();
        }));
        var client = factory.CreateClient(); var tokens = factory.Services.GetRequiredService<ITokenService>(); client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.CreateAccessToken(new AccessTokenRequest(_actorUserId, _organizationId, "async@example.com", "x", [RoleNames.OrganizationOwner], PermissionConstants.All, Guid.NewGuid(), DateTimeOffset.UtcNow)).Value); return client;
    }

    private sealed class FakeRepository : ISimulationJobRepository
    {
        public List<SimulationJob> Jobs { get; } = []; public List<OutboxMessage> Outbox { get; } = []; public List<IdempotencyRecord> Idempotency { get; } = []; public List<AuditEvent> Audit { get; } = [];
        public SimulationJob Add(SimulationJob j) { Jobs.Add(j); return j; } public OutboxMessage AddOutboxMessage(OutboxMessage m) { Outbox.Add(m); return m; } public IdempotencyRecord AddIdempotencyRecord(IdempotencyRecord r) { Idempotency.Add(r); return r; } public void AddAudit(AuditEvent a) => Audit.Add(a);
        public Task<SimulationJob?> FindAsync(Guid id, Guid org, CancellationToken cancellationToken = default) => Task.FromResult(Jobs.FirstOrDefault(j => j.Id == id && j.OrganizationId == org));
        public Task<bool> TryClaimAsync(Guid id, Guid org, string claimedBy, TimeSpan claimExpiry, DateTimeOffset now, CancellationToken cancellationToken = default) => Task.FromResult(false); public Task<bool> ConsumerKeyExistsAsync(Guid org, string key, CancellationToken cancellationToken = default) => Task.FromResult(false);
        public Task<SimulationJob?> FindByIdempotencyKeyAsync(Guid org, Guid portfolio, string key, CancellationToken cancellationToken = default) => Task.FromResult(Jobs.FirstOrDefault(j => j.OrganizationId == org && j.PortfolioId == portfolio && j.IdempotencyKey == key));
        public Task<IdempotencyRecord?> FindIdempotencyRecordAsync(Guid org, Guid portfolio, string key, CancellationToken cancellationToken = default) { var stored = $"simulation.create:{org:D}:{portfolio:D}:{key}"; return Task.FromResult(Idempotency.FirstOrDefault(i => i.OrganizationId == org && i.Key == stored)); } public Task SaveChangesAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class ApiMarketData : IRiskMarketDataProvider { public Task<RiskMarketDataSnapshot> GetPriceHistoryAsync(IReadOnlyList<string> tickers, int lookbackDays, CancellationToken cancellationToken = default) => Task.FromResult(new RiskMarketDataSnapshot([new RiskPriceSeries("AAA", ["2024-12-30", "2024-12-31"], [100, 101])], "daily_prices", "2024-12-31", false)); }
    private sealed class ApiRiskEngine : IRiskCalculationEngine
    {
        public Task<RiskCalculationEngineResponse> CalculateRiskAsync(RiskCalculationEngineRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<SimulationEngineResponse> RunMonteCarloAsync(SimulationEngineRequest request, CancellationToken cancellationToken = default) => Task.FromResult(new SimulationEngineResponse(new RiskEngineMetadata(request.Base.RequestId, request.Base.CorrelationId, CacheKeyBuilder.EngineVersion, CacheKeyBuilder.CalculationVersion, CacheKeyBuilder.SimulationModel, 1, [], []), new PercentileResult(100, 100, 100, 100, 100, 100, 100), 1, 1, 0, 100, [[100d]], 0, 100, request.NumSimulations, request.TimeHorizon));
    }
    private sealed class ApiRiskCalculationRepository : IRiskCalculationRepository { public RiskCalculation Add(RiskCalculation c) => c; public void AddSimulationResult(PortfolioRisk.Domain.SimulationResult s) { } public void AddAudit(AuditEvent a) { } public Task<RiskCalculation?> FindAsync(Guid id, Guid org, CancellationToken cancellationToken = default) => Task.FromResult<RiskCalculation?>(null); public Task<List<RiskCalculation>> ListAsync(Guid org, CancellationToken cancellationToken = default) => Task.FromResult(new List<RiskCalculation>()); public Task SaveChangesAsync(CancellationToken cancellationToken = default) => Task.CompletedTask; }
}
