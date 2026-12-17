using System.Security.Claims;
using System.Text.Encodings.Web;
using FluentAssertions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using PortfolioRisk.Api.Extensions;
using PortfolioRisk.Application.Authorization;
using Xunit;

namespace PortfolioRisk.Api.IntegrationTests.Middleware;

public sealed class PermissionDenialStatusTests
{
    [Fact]
    public async Task Permission_allow_sets_succeeded()
    {
        var permissions = Substitute.For<IPermissionService>();
        permissions.HasPermissionAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
        var identity = new ClaimsIdentity(
            [new Claim("sub", Guid.NewGuid().ToString()), new Claim("organization_id", Guid.NewGuid().ToString())],
            authenticationType: "Bearer");
        var requirement = new PermissionRequirement(PermissionConstants.UsersManage);
        var context = new AuthorizationHandlerContext([requirement], new ClaimsPrincipal(identity), resource: null);
        var handler = new PermissionRequirementHandler(permissions);

        await handler.HandleAsync(context);

        context.HasSucceeded.Should().BeTrue();
    }

    [Fact]
    public async Task Permission_allow_calls_next_when_middleware_permission_is_granted()
    {
        var permissions = Substitute.For<IPermissionService>();
        permissions.HasPermissionAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
        permissions.GetPermissionsAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Array.Empty<string>());
        permissions.GetRolesAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Array.Empty<string>());

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(permissions);
        services.AddSingleton<IAuthorizationHandler, PermissionRequirementHandler>();
        services.AddAuthentication("Test").AddScheme<AuthenticationSchemeOptions, TestAuthHandler>("Test", _ => { });
        services.AddAuthorization(options =>
        {
            options.AddPolicy(PermissionConstants.UsersManage, policy => policy.Requirements.Add(new PermissionRequirement(PermissionConstants.UsersManage)));
        });
        await using var provider = services.BuildServiceProvider();
        var policyProvider = provider.GetRequiredService<IAuthorizationPolicyProvider>();
        var identity = new ClaimsIdentity(
            [new Claim("sub", Guid.NewGuid().ToString()), new Claim("organization_id", Guid.NewGuid().ToString())], "Bearer");
        var context = new DefaultHttpContext { RequestServices = provider, User = new ClaimsPrincipal(identity) };
        context.SetEndpoint(new Endpoint(_ => Task.CompletedTask, new EndpointMetadataCollection(new AuthorizeAttribute(PermissionConstants.UsersManage)), "allow"));
        var nextCalled = false;
        var middleware = new AuthorizationMiddleware(_ => { nextCalled = true; return Task.CompletedTask; }, policyProvider);

        await middleware.Invoke(context);

        nextCalled.Should().BeTrue();
    }

    [Fact]
    public async Task Permission_denial_returns_403_not_500()
    {
        var permissions = Substitute.For<IPermissionService>();
        permissions.HasPermissionAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(false);
        permissions.GetPermissionsAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Array.Empty<string>());
        permissions.GetRolesAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Array.Empty<string>());

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(permissions);
        services.AddSingleton<IAuthorizationHandler, PermissionRequirementHandler>();
        services.AddAuthentication("Test")
            .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>("Test", _ => { });
        services.AddAuthorization(options =>
        {
            options.AddPolicy(
                PermissionConstants.UsersManage,
                policy => policy.Requirements.Add(new PermissionRequirement(PermissionConstants.UsersManage)));
        });

        await using var provider = services.BuildServiceProvider();
        var policyProvider = provider.GetRequiredService<IAuthorizationPolicyProvider>();

        var identity = new ClaimsIdentity(
            [
                new Claim("sub", Guid.NewGuid().ToString()),
                new Claim("organization_id", Guid.NewGuid().ToString()),
            ],
            authenticationType: "Bearer");

        var context = new DefaultHttpContext
        {
            RequestServices = provider,
            User = new ClaimsPrincipal(identity),
        };
        context.Response.Body = new MemoryStream();
        context.SetEndpoint(new Endpoint(
            _ => Task.CompletedTask,
            new EndpointMetadataCollection(new AuthorizeAttribute(PermissionConstants.UsersManage)),
            "permission-denial-test"));

        var nextCalled = false;
        var middleware = new AuthorizationMiddleware(
            _ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            },
            policyProvider);

        await middleware.Invoke(context);

        context.Response.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        context.Response.StatusCode.Should().NotBe(StatusCodes.Status500InternalServerError);
        nextCalled.Should().BeFalse();
    }

    private sealed class TestAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(AuthenticateResult.NoResult());

        protected override Task HandleForbiddenAsync(AuthenticationProperties properties)
        {
            Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }
    }
}
