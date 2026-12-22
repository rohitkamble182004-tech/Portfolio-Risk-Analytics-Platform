using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace PortfolioRisk.ContractTests;

public sealed class ApiStartupSmokeTests
{
    [Fact]
    public async Task Host_starts_and_health_live_returns_200()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(web =>
        {
            web.UseEnvironment("Development");
            web.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Jwt:SigningKey"] = "dev-only-smoke-test-signing-key-32-chars-minimum-123456",
                    ["Jwt:Issuer"] = "portfolio-risk-api",
                    ["Jwt:Audience"] = "portfolio-risk-clients"
                });
            });
        });

        using var client = factory.CreateClient();
        var response = await client.GetAsync("/health/live");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
