using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NSubstitute;
using PortfolioRisk.Api.Health;
using PortfolioRisk.Api.Middleware;
using Xunit;

namespace PortfolioRisk.Api.IntegrationTests.Middleware;

public sealed class SecretLeakageRegressionTests
{
    private static readonly string[] SensitiveFragments =
    [
        "Password",
        "password",
        "super-secret",
        "Password=super-secret",
        "Pwd",
        "client-secret-value",
        "client_secret",
        "ConnectionString",
        "ConnectionStrings",
        "Host=localhost;Database=risk;Username=app;Password=super-secret",
        "POSTGRES_PASSWORD",
        "REPLACE_WITH_LOCAL_ONLY_SECRET",
        "RefreshToken",
        "refresh_token",
        "raw-refresh-token",
        "JWT",
        "jwt",
        "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiIxIn0.signature",
        "Authorization",
        "Bearer abc.def.ghi",
        "StackTrace",
        "C:\\private\\file.cs",
        "at PortfolioRisk.Secret.Method",
    ];

    [Fact]
    public async Task Production_ProblemDetails_and_internal_logs_do_not_leak_passwords_secrets_connection_strings_refresh_tokens_JWTs_or_stack_secrets()
    {
        var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Request.Path = "/api/v1/auth/login";
        context.Request.Method = "POST";
        context.Response.Body = new MemoryStream();
        context.Items[CorrelationIdMiddleware.HttpContextItemKey] = "corr-regression-test";

        var environment = Substitute.For<IHostEnvironment>();
        environment.EnvironmentName.Returns("Production");
        var logger = Substitute.For<ILogger<ExceptionHandlingMiddleware>>();

        var sensitivePayload =
            "Password=super-secret; password=super-secret; Pwd=super-secret" +
            "; client_secret=client-secret-value; Secret=client-secret-value" +
            "; ConnectionStrings__Default=Host=localhost;Database=risk;Username=app;Password=super-secret" +
            "; ConnectionString=Host=localhost;Database=risk;Username=app;Password=super-secret" +
            "; POSTGRES_PASSWORD=REPLACE_WITH_LOCAL_ONLY_SECRET" +
            "; refresh_token=raw-refresh-token; RefreshToken=raw-refresh-token" +
            "; JWT=eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiIxIn0.signature" +
            "; Authorization=Bearer eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiIxIn0.signature" +
            "; Bearer abc.def.ghi" +
            "; stack trace at PortfolioRisk.Secret.Method" +
            @"; C:\private\file.cs";
        var inner = new InvalidOperationException(sensitivePayload);
        var exception = new Exception("outer safe label; Password=super-secret; ConnectionStrings__Default=Host=localhost;Password=super-secret", inner);
        exception.Data["Password"] = "super-secret";
        exception.Data["RefreshToken"] = "raw-refresh-token";

        var middleware = new ExceptionHandlingMiddleware(_ => throw exception, logger, environment);
        await middleware.InvokeAsync(context);

        context.Response.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);
        context.Response.ContentType.Should().Be("application/problem+json");
        context.Response.Body.Position = 0;
        var body = await new StreamReader(context.Response.Body).ReadToEndAsync();

        AssertNoSensitiveFragments(body);

        var logOutput = string.Join("\n", logger.ReceivedCalls()
            .SelectMany(call => call.GetArguments().Where(arg => arg is not null).Select(arg => arg!.ToString() ?? string.Empty)));
        AssertNoSensitiveValues(logOutput);
    }

    [Fact]
    public async Task Thrown_exception_internal_logs_do_not_include_stack_traces_or_sensitive_values()
    {
        var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Request.Path = "/api/v1/auth/login";
        context.Request.Method = "POST";
        context.Response.Body = new MemoryStream();
        context.Items[CorrelationIdMiddleware.HttpContextItemKey] = "corr-no-stack-regression";

        var environment = Substitute.For<IHostEnvironment>();
        environment.EnvironmentName.Returns("Production");
        var logger = Substitute.For<ILogger<ExceptionHandlingMiddleware>>();

        var sensitiveMessage =
            "Password=super-secret; ConnectionString=Host=localhost;Database=risk;Password=super-secret;" +
            " refresh_token=raw-refresh-token; JWT=eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiIxIn0.signature;" +
            " Bearer abc.def.ghi";
        var inner = new InvalidOperationException("inner Password=super-secret; ConnectionString=Host=localhost;Password=super-secret");
        var middleware = new ExceptionHandlingMiddleware(
            _ => throw new InvalidOperationException(sensitiveMessage, inner),
            logger,
            environment);

        await middleware.InvokeAsync(context);

        var logOutput = string.Join("\n", logger.ReceivedCalls()
            .SelectMany(call => call.GetArguments().Where(arg => arg is not null).Select(arg => arg!.ToString() ?? string.Empty)));

        AssertNoSensitiveValues(logOutput);
        logOutput.Should().NotContain("   at ");
        logOutput.Should().NotContain("StackTrace");
        logOutput.Should().NotContain("stack trace");
        logOutput.Should().NotContain("End of inner exception stack trace");
        logOutput.Should().NotContain(nameof(Thrown_exception_internal_logs_do_not_include_stack_traces_or_sensitive_values));
    }

    [Fact]
    public async Task Health_check_failure_logs_do_not_include_stack_traces_or_sensitive_values()
    {
        var sensitiveMessage =
            "Password=super-secret; ConnectionString=Host=localhost;Password=super-secret;" +
            " refresh_token=raw-refresh-token; JWT=eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiIxIn0.signature;" +
            " Bearer abc.def.ghi; ConnectionString=Host=localhost;Database=risk;Password=super-secret";
        var engine = Substitute.For<PortfolioRisk.Application.Abstractions.Risk.IRiskEngineClient>();
        engine.CheckEngineHealthAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns<PortfolioRisk.Application.Abstractions.Risk.RiskEngineHealthResult>(_ => throw new InvalidOperationException(sensitiveMessage));

        var httpContext = new DefaultHttpContext();
        var httpContextAccessor = Substitute.For<IHttpContextAccessor>();
        httpContextAccessor.HttpContext.Returns(httpContext);
        var logger = Substitute.For<ILogger<RiskEngineHealthCheck>>();
        var check = new RiskEngineHealthCheck(engine, new PortfolioRisk.Application.Abstractions.Risk.RiskEngineOptions(), logger, httpContextAccessor);

        var result = await check.CheckHealthAsync(new Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckContext());

        result.Status.Should().Be(Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Unhealthy);
        var logOutput = string.Join("\n", logger.ReceivedCalls()
            .SelectMany(call => call.GetArguments().Where(arg => arg is not null).Select(arg => arg!.ToString() ?? string.Empty)));

        AssertNoSensitiveValues(logOutput);
        logOutput.Should().NotContain("   at ");
        logOutput.Should().NotContain("StackTrace");
        logOutput.Should().NotContain("stack trace");
        logOutput.Should().NotContain(nameof(Health_check_failure_logs_do_not_include_stack_traces_or_sensitive_values));
    }

    [Fact]
    public async Task Unhealthy_health_response_does_not_include_exception_or_configuration_details()
    {
        var engine = Substitute.For<PortfolioRisk.Application.Abstractions.Risk.IRiskEngineClient>();
        engine.CheckEngineHealthAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<PortfolioRisk.Application.Abstractions.Risk.RiskEngineHealthResult>(
                new InvalidOperationException(
                    "Password=super-secret; ConnectionStrings__Default=Host=localhost;Password=super-secret; refresh_token=raw-refresh-token; JWT=eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiIxIn0.signature; secret=client-secret-value; stack")));

        var httpContext = new DefaultHttpContext();
        var httpContextAccessor = Substitute.For<IHttpContextAccessor>();
        httpContextAccessor.HttpContext.Returns(httpContext);
        var logger = Substitute.For<ILogger<RiskEngineHealthCheck>>();
        var check = new RiskEngineHealthCheck(engine, new PortfolioRisk.Application.Abstractions.Risk.RiskEngineOptions(), logger, httpContextAccessor);

        var result = await check.CheckHealthAsync(new Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckContext());

        result.Status.Should().Be(Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Unhealthy);
        result.Description.Should().NotContain("Password").And.NotContain("ConnectionString").And.NotContain("JWT").And.NotContain("StackTrace");
        result.Exception.Should().BeNull(); // don't attach raw exception to health-check output
        var serializedData = string.Join("\n", result.Data.Select(kvp => kvp.Key + "=" + kvp.Value));
        AssertNoSensitiveFragments(serializedData);
    }

    private static void AssertNoSensitiveValues(string value)
    {
        var forbiddenValues = new[]
        {
            "super-secret", "Password=super-secret", "password=super-secret", "Pwd=super-secret",
            "Host=localhost;Database=risk;Username=app;Password=super-secret",
            "REPLACE_WITH_LOCAL_ONLY_SECRET", "POSTGRES_PASSWORD=REPLACE_WITH_LOCAL_ONLY_SECRET",
            "raw-refresh-token", "refresh_token=raw-refresh-token", "RefreshToken=raw-refresh-token",
            "client-secret-value", "client_secret=client-secret-value", "Secret=client-secret-value",
            "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiIxIn0.signature",
            "Bearer eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiIxIn0.signature",
            "Authorization=Bearer eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiIxIn0.signature",
            "Bearer abc.def.ghi", "JWT=eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiIxIn0.signature",
        };

        foreach (var forbidden in forbiddenValues)
        {
            value.Should().NotContain(forbidden, $"sensitive value `{forbidden}` must not be exposed");
        }
    }

    private static void AssertNoSensitiveFragments(string value)
    {
        var forbidden = new[]
        {
            "Password", "password", "super-secret", "Pwd",
            "ConnectionString", "ConnectionStrings", "Host=localhost;Database=risk;Username=app;Password=super-secret",
            "POSTGRES_PASSWORD", "REPLACE_WITH_LOCAL_ONLY_SECRET", "RefreshToken", "refresh_token", "raw-refresh-token",
            "JWT", "jwt", "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiIxIn0.signature",
            "Authorization", "Bearer abc.def.ghi", "StackTrace", "C:\\private\\file.cs", "at PortfolioRisk.Secret.Method",
            "client-secret-value", "client_secret", "raw-refresh-token", "stack trace",
        };

        foreach (var fragment in forbidden)
        {
            value.Should().NotContain(fragment, $"sensitive fragment `{fragment}` must not be exposed");
        }
    }
}
