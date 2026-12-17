using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Xunit;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PortfolioRisk.Api.Middleware;
using PortfolioRisk.Application.Abstractions.Risk;

namespace PortfolioRisk.Api.IntegrationTests.Health;

public sealed class HealthEndpointTests : IDisposable
{
    private readonly WebApplicationFactory<Program> _factory = new();

    [Fact]
    public async Task Health_live_returns_healthy_without_calling_any_dependency()
    {
        var engine = SubstituteFake.FailIfCalled();
        using var client = CreateClient(engine);

        var response = await client.GetAsync("/health/live");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("status").GetString().Should().Be("Healthy");
        json.GetProperty("checks").EnumerateArray().Should().BeEmpty();
        engine.CallCount.Should().Be(0);
    }

    [Fact]
    public async Task Health_ready_returns_healthy_when_Python_engine_is_available()
    {
        var engine = new FakeRiskEngineClient { Result = new RiskEngineHealthResult(true, "1.0.0-phase2", true, true, true, true, []) };
        using var client = CreateClient(engine);

        var response = await client.GetAsync("/health/ready");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("status").GetString().Should().Be("Healthy");
        var checks = json.GetProperty("checks").EnumerateArray().ToArray();
        checks.Should().ContainSingle();
        checks[0].GetProperty("name").GetString().Should().Be("python_risk_engine");
        checks[0].GetProperty("data").GetProperty("engineVersion").GetString().Should().Be("1.0.0-phase2");
        engine.CallCount.Should().Be(1);
    }

    [Fact]
    public async Task Health_ready_returns_degraded_when_engine_components_are_unavailable()
    {
        var engine = new FakeRiskEngineClient { Result = new RiskEngineHealthResult(false, "1.0.0-phase2", true, true, false, true, []) };
        using var client = CreateClient(engine);

        var response = await client.GetAsync("/health/ready");

        // ASP.NET Core returns 503 only for Unhealthy; Degraded returns HTTP 200.
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("status").GetString().Should().Be("Degraded");
    }

    [Fact]
    public async Task Health_ready_returns_unhealthy_when_Python_engine_is_unavailable()
    {
        var engine = new FakeRiskEngineClient { Throw = true };
        using var client = CreateClient(engine);

        var response = await client.GetAsync("/health/ready");

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("status").GetString().Should().Be("Unhealthy");
        response.Content.Headers.ToString().Should().NotContain("Cygrpc");
        var body = await response.Content.ReadAsStringAsync();
        body.Should().NotContain("Password");
        body.Should().NotContain("StackTrace");
    }

    [Fact]
    public async Task Correlation_ID_is_accepted_and_returned()
    {
        using var client = CreateClient(new FakeRiskEngineClient());
        var correlationId = "corr-phase2-test-123";
        var request = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        request.Headers.TryAddWithoutValidation(CorrelationIdMiddleware.HeaderName, correlationId);

        var response = await client.SendAsync(request);

        response.Headers.TryGetValues(CorrelationIdMiddleware.HeaderName, out var values).Should().BeTrue();
        values!.Single().Should().Be(correlationId);
    }

    [Fact]
    public async Task Correlation_ID_is_created_when_missing_or_unsafe()
    {
        using var client = CreateClient(new FakeRiskEngineClient());
        var request = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        request.Headers.TryAddWithoutValidation(CorrelationIdMiddleware.HeaderName, "bad id with spaces");

        var response = await client.SendAsync(request);

        var returned = response.Headers.GetValues(CorrelationIdMiddleware.HeaderName).Single();
        returned.Should().NotBe("bad id with spaces");
        Guid.TryParse(returned, out _).Should().BeTrue(); // Guid.NewGuid().ToString("N") also tries parse
    }

    [Fact]
    public async Task OpenAPI_endpoint_is_available_in_development()
    {
        var factory = _factory.WithWebHostBuilder(web => web.UseEnvironment("Development"));
        using var client = CreateClient(new FakeRiskEngineClient(), factory);

        var response = await client.GetAsync("/swagger/v1/swagger.json");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var document = await response.Content.ReadFromJsonAsync<JsonElement>();
        document.GetProperty("info").GetProperty("title").GetString().Should().Be("Portfolio Risk API");
        document.GetProperty("paths").EnumerateObject().Select(p => p.Name).Should().Contain("/health/live").And.Contain("/health/ready");
    }

    [Fact]
    public async Task No_auth_or_user_endpoints_are_exposed_beyond_phase4a_and_phase4b()
    {
        using var client = CreateClient(new FakeRiskEngineClient());

        foreach (var path in new[] { "/api/v1/auth", "/api/v1/users" })
        {
            var response = await client.GetAsync(path);
            response.StatusCode.Should().Be(HttpStatusCode.NotFound, path);
        }
    }

    private HttpClient CreateClient(FakeRiskEngineClient engine, WebApplicationFactory<Program>? factory = null)
    {
        var host = (factory ?? _factory).WithWebHostBuilder(web =>
        {
            web.UseSetting("FEATURE__ENABLE_GRPC_ENGINE_HEALTH", "true");
            web.ConfigureServices(services =>
            {
                services.RemoveAll<IRiskEngineClient>();
                services.AddSingleton<IRiskEngineClient>(engine);
            });
        });
        return host.CreateClient();
    }

    public void Dispose() => _factory.Dispose();

    private static class SubstituteFake
    {
        public static FakeRiskEngineClient FailIfCalled() => new() { Throw = true };
    }

    private sealed class FakeRiskEngineClient : IRiskEngineClient
    {
        public int CallCount { get; private set; }
        public bool Throw { get; set; }
        public RiskEngineHealthResult Result { get; set; } = new(true, "fake-engine", true, true, true, true, []);

        public Task<RiskEngineHealthResult> CheckEngineHealthAsync(string requestId, string correlationId, string organizationId, CancellationToken cancellationToken = default)
        {
            CallCount++;
            if (Throw) throw new InvalidOperationException("secret connection string Cygrpc stack trace");
            return Task.FromResult(Result);
        }
    }
}
