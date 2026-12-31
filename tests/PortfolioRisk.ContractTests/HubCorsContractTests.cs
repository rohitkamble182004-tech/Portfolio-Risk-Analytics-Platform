using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace PortfolioRisk.ContractTests;

public sealed class HubCorsContractTests
{
    [Fact]
    public async Task PortfolioHub_negotiate_preflight_allows_credentials_for_explicit_origin()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(web =>
        {
            web.UseEnvironment("Development");
        });
        using var client = factory.CreateClient();

        using var req = new HttpRequestMessage(HttpMethod.Options, "/hubs/portfolio/negotiate?negotiateVersion=1");
        req.Headers.Add("Origin", "http://localhost:3000");
        req.Headers.Add("Access-Control-Request-Method", "POST");
        req.Headers.Add("Access-Control-Request-Headers", "authorization,x-requested-with");

        var response = await client.SendAsync(req);

        // Preflight should be granted by explicit-origin CORS policy (never wildcard+credentials).
        response.StatusCode.Should().BeOneOf(HttpStatusCode.NoContent, HttpStatusCode.OK);
        response.Headers.TryGetValues("Access-Control-Allow-Origin", out var allowOrigin).Should().BeTrue();
        allowOrigin!.Should().Contain("http://localhost:3000");
        response.Headers.TryGetValues("Access-Control-Allow-Credentials", out var allowCreds).Should().BeTrue();
        allowCreds!.Should().Contain("true");
    }
}
