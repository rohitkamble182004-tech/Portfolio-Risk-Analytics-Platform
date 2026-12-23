using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PortfolioRisk.Application.Abstractions.AI;
using PortfolioRisk.Infrastructure.AI;
using Xunit;

namespace PortfolioRisk.Infrastructure.Tests;

public sealed class GeminiModelRegistryTests
{
    [Fact]
    public async Task Configured_model_absent_selects_listed_flash_model()
    {
        var handler = new StubHandler(_ => Json(HttpStatusCode.OK, """
            {"models":[
              {"name":"models/gemini-2.5-pro","supportedGenerationMethods":["generateContent"]},
              {"name":"models/gemini-flash-latest","supportedGenerationMethods":["generateContent"]},
              {"name":"models/gemini-flash-lite-latest","supportedGenerationMethods":["generateContent"]},
              {"name":"models/gemini-2.5-flash-image","supportedGenerationMethods":["generateContent"]}
            ]}
            """));
        var registry = CreateRegistry(handler, configured: "gemini-2.5-flash");

        var resolved = await registry.ResolveModelAsync("gemini", "gemini-2.5-flash");

        resolved.Should().Be("gemini-flash-lite-latest");
    }

    [Fact]
    public async Task Configured_model_present_is_kept()
    {
        var handler = new StubHandler(_ => Json(HttpStatusCode.OK, """
            {"models":[
              {"name":"models/gemini-2.5-flash","supportedGenerationMethods":["generateContent"]},
              {"name":"models/gemini-flash-lite-latest","supportedGenerationMethods":["generateContent"]}
            ]}
            """));
        var registry = CreateRegistry(handler, configured: "gemini-2.5-flash");

        var resolved = await registry.ResolveModelAsync("gemini", "gemini-2.5-flash");

        resolved.Should().Be("gemini-2.5-flash");
    }

    [Fact]
    public async Task Fallback_excludes_unavailable_model()
    {
        var handler = new StubHandler(_ => Json(HttpStatusCode.OK, """
            {"models":[
              {"name":"models/gemini-2.5-flash","supportedGenerationMethods":["generateContent"]},
              {"name":"models/gemini-flash-lite-latest","supportedGenerationMethods":["generateContent"]},
              {"name":"models/gemini-flash-latest","supportedGenerationMethods":["generateContent"]}
            ]}
            """));
        var registry = CreateRegistry(handler, configured: "gemini-2.5-flash");

        var fallback = await registry.ResolveFallbackFlashModelAsync("gemini-2.5-flash", excludeModel: "gemini-2.5-flash");

        fallback.Should().Be("gemini-flash-lite-latest");
    }

    private static ConfigModelCapabilityRegistry CreateRegistry(HttpMessageHandler handler, string configured)
    {
        var options = Options.Create(new AiOptions
        {
            Gemini = new GeminiOptions { ApiKey = "test-key", Model = configured }
        });
        return new ConfigModelCapabilityRegistry(new FakeFactory(handler), options, NullLogger<ConfigModelCapabilityRegistry>.Instance);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) => new(status)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json")
    };

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }

    private sealed class FakeFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false)
        {
            BaseAddress = new Uri("https://generativelanguage.googleapis.com")
        };
    }
}
