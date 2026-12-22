using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using PortfolioRisk.Application.Abstractions.AI;
using PortfolioRisk.Infrastructure.AI;
using Xunit;

namespace PortfolioRisk.Infrastructure.Tests;

public sealed class M8FeedTests
{
    private static AiOptions DefaultOptions(bool freeTier = true) => new()
    {
        Gemini = new GeminiOptions { ApiKey = "test-gemini", Model = "gemini-2.5-flash", FreeTier = freeTier },
        Groq = new GroqOptions { ApiKey = "test-groq", Model = "llama-3.3-70b-versatile", FreeTier = freeTier },
        Guards = new AiGuardOptions { MaxOutputTokens = 256, PerUserPerMinute = 100, DailyTokenQuotaPerUser = 100000, TimeoutSeconds = 5, MaxRetries = 1 },
        News = new NewsOptions { ApiKey = "", Provider = "finnhub", BaseUrl = "https://finnhub.io/api/v1" }
    };

    private static IAIProvider FakeProvider(string name, Func<AiCompletionRequest, CancellationToken, Task<AiCompletionResult>> impl)
    {
        var p = Substitute.For<IAIProvider>();
        p.ProviderName.Returns(name);
        p.CompleteAsync(Arg.Any<AiCompletionRequest>(), Arg.Any<CancellationToken>()).Returns(ci => impl(ci.Arg<AiCompletionRequest>(), ci.Arg<CancellationToken>()));
        return p;
    }

    private static IAgentRouter BuildRouter(IPortfolioSummaryTool summary, IRiskMetricsTool risk, INewsTool news)
        => new AgentRouter(new IAgent[]
        {
            new PortfolioIntelligenceAgent(summary, risk),
            new RiskIntelligenceAgent(risk, new ExplainMetricTool()),
            new EquityResearchAgent(Substitute.For<ICompanyFundamentalsTool>()),
            new MarketAnalystAgent(news),
            new ReportGeneratorAgent(summary, risk),
        });

    [Fact]
    public async Task MarketAnalyst_news_unavailable_returns_no_recent_news_no_invented_headline()
    {
        var options = Options.Create(DefaultOptions(freeTier: true));
        var summary = Substitute.For<IPortfolioSummaryTool>(); summary.Name.Returns("GetPortfolioSummary");
        var risk = Substitute.For<IRiskMetricsTool>(); risk.Name.Returns("GetRiskMetrics");
        var news = Substitute.For<INewsTool>(); news.Name.Returns("GetRecentNews");
        var newsJson = "{\"tool\":\"GetRecentNews\",\"symbol\":\"AAPL\",\"status\":\"unavailable\",\"unavailableReason\":\"news feed not configured\",\"provider\":\"finnhub\",\"headlines\":[]}";
        news.ExecuteAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<(string, object)>((newsJson, new { })));

        var router = BuildRouter(summary, risk, news);
        var gemini = FakeProvider("gemini", (_, _) => Task.FromResult(new AiCompletionResult("gemini", "gemini-2.5-flash",
            "No recent news available for AAPL. Reason: news feed not configured (provider finnhub).", new AiUsage(1, 1, 0), TimeSpan.FromMilliseconds(1), false)));
        var groq = FakeProvider("groq", (_, _) => throw new Exception("should not be called"));
        var providerRouter = new AiProviderRouter(new[] { gemini, groq }, new DefaultFallbackPolicy(), NullLogger<AiProviderRouter>.Instance);
        var svc = new AiAskService(providerRouter, router, new InMemoryAiUsageTracker(options), options, NullLogger<AiAskService>.Instance);

        var result = await svc.AskAsync("u1", "o1", new AiAskRequest("latest news on AAPL?", Guid.NewGuid(), "synthetic"));

        result.AgentName.Should().Be("market_analyst");
        result.Answer.Should().Contain("No recent news available");
        result.Answer.Should().NotContain("breaking");
        result.Answer.Should().NotContain("announced");
    }

    [Fact]
    public async Task Grounding_rejects_injected_fake_headline_date()
    {
        var options = Options.Create(DefaultOptions(freeTier: true));
        var summary = Substitute.For<IPortfolioSummaryTool>(); summary.Name.Returns("GetPortfolioSummary");
        var risk = Substitute.For<IRiskMetricsTool>(); risk.Name.Returns("GetRiskMetrics");
        var news = Substitute.For<INewsTool>(); news.Name.Returns("GetRecentNews");
        // Tool output contains no 2099 date numbers.
        var newsJson = "{\"tool\":\"GetRecentNews\",\"symbol\":\"AAPL\",\"status\":\"ok\",\"provider\":\"finnhub\",\"headlines\":[{\"headline\":\"Apple updates product line\",\"source\":\"Reuters\",\"publishedAt\":\"2026-12-20T10:00:00Z\",\"provider\":\"finnhub\"}]}";
        news.ExecuteAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<(string, object)>((newsJson, new { })));
        var router = BuildRouter(summary, risk, news);
        var gemini = FakeProvider("gemini", (_, _) => Task.FromResult(new AiCompletionResult("gemini", "gemini-2.5-flash",
            "Fake headline: AAPL buys Mars (source: FakeWire, published 2099-01-01).", new AiUsage(1, 1, 0), TimeSpan.FromMilliseconds(1), false)));
        var groq = FakeProvider("groq", (_, _) => throw new Exception("should not be called"));
        var providerRouter = new AiProviderRouter(new[] { gemini, groq }, new DefaultFallbackPolicy(), NullLogger<AiProviderRouter>.Instance);
        var svc = new AiAskService(providerRouter, router, new InMemoryAiUsageTracker(options), options, NullLogger<AiAskService>.Instance);

        var act = () => svc.AskAsync("u1", "o1", new AiAskRequest("latest news on AAPL?", Guid.NewGuid(), "synthetic"));

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*grounding violation*");
    }

    [Fact]
    public async Task ReportGenerator_report_with_unavailable_metric_shows_not_available_no_number()
    {
        var options = Options.Create(DefaultOptions(freeTier: true));
        var summary = Substitute.For<IPortfolioSummaryTool>(); summary.Name.Returns("GetPortfolioSummary");
        summary.ExecuteAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<(string, object)>(("{\"tool\":\"GetPortfolioSummary\",\"portfolioName\":\"Demo\",\"baseCurrency\":\"USD\",\"portfolioId\":\"p1\",\"holdings\":[{\"ticker\":\"AAPL\",\"quantity\":2,\"avgCost\":100,\"weight\":1.0,\"assetClass\":\"equity\"}],\"latestRisk\":null}", new { })));
        var risk = Substitute.For<IRiskMetricsTool>(); risk.Name.Returns("GetRiskMetrics");
        risk.ExecuteAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<(string, object)>(("{\"tool\":\"GetRiskMetrics\",\"status\":\"unavailable\",\"unavailableReason\":\"No completed risk calculation found for this portfolio.\",\"latestRisk\":null}", new { })));

        var svc = new ReportGenerationService(summary, risk, options);
        var result = await svc.GenerateAsync("u1", "o1", new ReportRequest(Guid.NewGuid(), "synthetic", "md"));

        var md = System.Text.Encoding.UTF8.GetString(result.Bytes);
        md.Should().Contain("not available");
        md.Should().Contain("No completed risk calculation found for this portfolio.");
        md.Should().NotMatchRegex(@"VaR:\s*\d");
        md.Should().NotMatchRegex(@"CVaR:\s*\d");
    }

    [Fact]
    public async Task ReportGenerator_figures_match_tool_output()
    {
        var options = Options.Create(DefaultOptions(freeTier: true));
        var summary = Substitute.For<IPortfolioSummaryTool>(); summary.Name.Returns("GetPortfolioSummary");
        summary.ExecuteAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<(string, object)>(("{\"tool\":\"GetPortfolioSummary\",\"portfolioName\":\"Demo\",\"baseCurrency\":\"USD\",\"portfolioId\":\"p1\",\"holdings\":[{\"ticker\":\"AAPL\",\"quantity\":2,\"avgCost\":100,\"weight\":1.0,\"assetClass\":\"equity\"}],\"latestRisk\":null}", new { })));
        var risk = Substitute.For<IRiskMetricsTool>(); risk.Name.Returns("GetRiskMetrics");
        risk.ExecuteAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<(string, object)>(("{\"tool\":\"GetRiskMetrics\",\"status\":\"ok\",\"latestRisk\":{\"method\":\"historical\",\"engineVersion\":\"1.0\",\"lookbackDays\":252,\"confidenceLevel\":0.95,\"timeHorizon\":1,\"marketDataSource\":\"yfinance\",\"marketDataAsOfReference\":\"2026-12-20\",\"marketDataIsSynthetic\":false,\"result\":{\"var95\":1234.56,\"cvar95\":1500.0}}}", new { })));

        var svc = new ReportGenerationService(summary, risk, options);
        var result = await svc.GenerateAsync("u1", "o1", new ReportRequest(Guid.NewGuid(), "synthetic", "md"));

        var md = System.Text.Encoding.UTF8.GetString(result.Bytes);
        md.Should().Contain("1234.56");
        md.Should().Contain("1500");
        md.Should().Contain("historical");
        md.Should().Contain("yfinance");
        md.Should().Contain("AAPL");
    }

    [Fact]
    public async Task FreeTier_blocks_report_generation_for_real_portfolio()
    {
        var options = Options.Create(DefaultOptions(freeTier: true));
        var summary = Substitute.For<IPortfolioSummaryTool>(); summary.Name.Returns("GetPortfolioSummary");
        var risk = Substitute.For<IRiskMetricsTool>(); risk.Name.Returns("GetRiskMetrics");
        var svc = new ReportGenerationService(summary, risk, options);

        var act = () => svc.GenerateAsync("u1", "o1", new ReportRequest(Guid.NewGuid(), "real", "md"));

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*real user portfolio data is blocked*");
        await summary.DidNotReceive().ExecuteAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }
}
