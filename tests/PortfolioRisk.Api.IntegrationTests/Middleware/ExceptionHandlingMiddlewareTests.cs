using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NSubstitute;
using PortfolioRisk.Api.Middleware;
using Xunit;

namespace PortfolioRisk.Api.IntegrationTests.Middleware;

public sealed class ExceptionHandlingMiddlewareTests
{
    [Fact]
    public async Task Unhandled_exception_returns_safe_ProblemDetails_with_stable_code_and_correlation_and_no_internals()
    {
        var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Request.Path = "/health/ready";
        context.Request.Method = "GET";
        context.Response.Body = new MemoryStream();
        context.Items[CorrelationIdMiddleware.HttpContextItemKey] = "corr-exception-test";

        var environment = Substitute.For<IHostEnvironment>();
        environment.EnvironmentName.Returns("Production");
        var logger = Substitute.For<ILogger<ExceptionHandlingMiddleware>>();

        const string secretDetail = "Password=super-secret; C:\\private\\file.cs; stack";
        var middleware = new ExceptionHandlingMiddleware(
            _ => throw new InvalidOperationException(secretDetail),
            logger,
            environment);

        await middleware.InvokeAsync(context);

        context.Response.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);
        context.Response.ContentType.Should().Be("application/problem+json");
        context.Response.Headers[CorrelationIdMiddleware.HeaderName].ToString().Should().Be("corr-exception-test");

        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body);
        var body = await reader.ReadToEndAsync();
        var document = JsonDocument.Parse(body).RootElement;
        document.GetProperty("type").GetString().Should().NotBeNull();
        document.GetProperty("title").GetString().Should().Be("An unexpected error occurred.");
        document.GetProperty("status").GetInt32().Should().Be(500);
        document.GetProperty("detail").GetString().Should().NotContain("Password").And.NotContain("super-secret").And.NotContain("private").And.NotContain("stack");
        document.GetProperty("instance").GetString().Should().Be("/health/ready");
        document.GetProperty("errorCode").GetString().Should().Be("internal_error");
        document.GetProperty("correlationId").GetString().Should().Be("corr-exception-test");
        document.GetProperty("traceId").GetString().Should().NotBeNullOrWhiteSpace();
        body.Should().NotContain(secretDetail);
        body.Should().NotContain("InvalidOperationException");
    }
}
