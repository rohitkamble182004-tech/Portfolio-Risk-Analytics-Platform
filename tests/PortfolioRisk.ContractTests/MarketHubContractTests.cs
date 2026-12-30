using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;
using PortfolioRisk.Api.Clients;
using PortfolioRisk.Application.Authentication;
using PortfolioRisk.Application.Authorization;
using Xunit;

namespace PortfolioRisk.ContractTests;

public sealed class MarketHubContractTests
{
    private static readonly Guid UserId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid OrganizationId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private static WebApplicationFactory<Program> CreateFactory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(web =>
        {
            web.UseEnvironment("Development");
            web.ConfigureServices(services =>
            {
                services.RemoveAll<ILiveMarketDataProxy>();
                services.AddSingleton(Substitute.For<ILiveMarketDataProxy>());
                services.RemoveAll<ILiveMarketSubscriptionClient>();
                services.AddSingleton(Substitute.For<ILiveMarketSubscriptionClient>());
                var permissions = Substitute.For<IPermissionService>();
                permissions.GetPermissionsAsync(Arg.Any<Guid>(), Arg.Any<Guid>()).Returns(PermissionConstants.All);
                permissions.GetRolesAsync(Arg.Any<Guid>(), Arg.Any<Guid>()).Returns([RoleNames.OrganizationOwner]);
                services.RemoveAll<IPermissionService>();
                services.AddSingleton(permissions);
                var session = Substitute.For<ISessionValidator>();
                session.ValidateAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns(true);
                services.RemoveAll<ISessionValidator>();
                services.AddSingleton(session);
            });
        });

    [Fact]
    public async Task Market_hub_negotiate_requires_authentication()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var response = await client.PostAsync("/hubs/market/negotiate?negotiateVersion=1", null);
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Market_hub_negotiate_succeeds_with_existing_jwt()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var tokens = factory.Services.GetRequiredService<ITokenService>();
        var access = tokens.CreateAccessToken(new AccessTokenRequest(
            UserId, OrganizationId, "market@example.com", "stamp",
            [RoleNames.OrganizationOwner], PermissionConstants.All, Guid.NewGuid(), DateTimeOffset.UtcNow)).Value;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", access);

        var response = await client.PostAsync("/hubs/market/negotiate?negotiateVersion=1", null);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        doc.RootElement.GetProperty("connectionId").GetString().Should().NotBeNullOrWhiteSpace();
        doc.RootElement.GetProperty("availableTransports").GetArrayLength().Should().BeGreaterThan(0);
    }
}
