using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using PortfolioRisk.Application.Abstractions.AI;
using PortfolioRisk.Infrastructure.AI;
using Xunit;

namespace PortfolioRisk.Infrastructure.Tests;

public sealed class M7AgentTests
{
    private static AiOptions DefaultOptions(bool freeTier = true) => new()
    {
        Gemini = new GeminiOptions { ApiKey = "test-gemini", Model = "gemini-2.5-flash", FreeTier = freeTier },
        Groq = new GroqOptions { ApiKey = "test-groq", Model = "llama-3.3-70b-versatile", FreeTier = freeTier },
        Guards = new AiGuardOptions { MaxOutputTokens = 256, PerUserPerMinute = 100, DailyTokenQuotaPerUser = 100000, TimeoutSeconds = 5, MaxRetries = 1 }
    };

    private static IAIProvider FakeProvider(string name, Func<AiCompletionRequest, CancellationToken, Task<AiCompletionResult>> impl)
    {
        var p = Substitute.For<IAIProvider>();
        p.ProviderName.Returns(name);
        p.CompleteAsync(Arg.Any<AiCompletionRequest>(), Arg.Any<CancellationToken>()).Returns(ci => impl(ci.Arg<AiCompletionRequest>(), ci.Arg<CancellationToken>()));
        return p;
    }

    private static IAgentRouter BuildRouter(IPortfolioSummaryTool summary, IRiskMetricsTool risk, ICompanyFundamentalsTool fundamentals, IExplainMetricTool explain)
        => new AgentRouter(new IAgent[]
        {
            new PortfolioIntelligenceAgent(summary, risk),
            new RiskIntelligenceAgent(risk, explain),
            new EquityResearchAgent(fundamentals),
            new NotEnabledAgent("market_analyst"),
            new NotEnabledAgent("report_generator"),
        });

    [Fact]
    public void AgentRouter_routes_expected_questions()
    {
        var summary = Substitute.For<IPortfolioSummaryTool>(); summary.Name.Returns("GetPortfolioSummary");
        var risk = Substitute.For<IRiskMetricsTool>(); risk.Name.Returns("GetRiskMetrics");
        var fundamentals = Substitute.For<ICompanyFundamentalsTool>(); fundamentals.Name.Returns("GetCompanyFundamentals");
        var explain = Substitute.For<IExplainMetricTool>(); explain.Name.Returns("ExplainMetric");
        var router = BuildRouter(summary, risk, fundamentals, explain);

        router.Route("what are my biggest risks?").Name.Should().Be("portfolio_intelligence");
        router.Route("explain my VaR").Name.Should().Be("risk_intelligence");
        router.Route("tell me about AAPL").Name.Should().Be("equity_research");
        router.Route("something totally unknown").Name.Should().Be("portfolio_intelligence");
    }

    [Fact]
    public async Task FreeTier_blocks_real_portfolio_for_any_agent()
    {
        var options = Options.Create(DefaultOptions(freeTier: true));
        var summary = Substitute.For<IPortfolioSummaryTool>(); summary.Name.Returns("GetPortfolioSummary");
        var risk = Substitute.For<IRiskMetricsTool>(); risk.Name.Returns("GetRiskMetrics");
        var fundamentals = Substitute.For<ICompanyFundamentalsTool>(); fundamentals.Name.Returns("GetCompanyFundamentals");
        var explain = Substitute.For<IExplainMetricTool>(); explain.Name.Returns("ExplainMetric");
        var agentRouter = BuildRouter(summary, risk, fundamentals, explain);
        var providerRouter = Substitute.For<IAIProviderRouter>();
        var svc = new AiAskService(providerRouter, agentRouter, new InMemoryAiUsageTracker(options), options, NullLogger<AiAskService>.Instance);

        foreach (var question in new[] { "what are my biggest risks?", "explain my VaR", "tell me about AAPL" })
        {
            var act = () => svc.AskAsync("u1", "o1", new AiAskRequest(question, Guid.NewGuid(), "real"));
            await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*real user portfolio data is blocked*");
        }

        await providerRouter.DidNotReceive().CompleteAsync(Arg.Any<AiCompletionRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RiskIntelligence_unavailable_metric_returns_not_available_with_no_number()
    {
        var options = Options.Create(DefaultOptions(freeTier: true));
        var summary = Substitute.For<IPortfolioSummaryTool>(); summary.Name.Returns("GetPortfolioSummary");
        var risk = Substitute.For<IRiskMetricsTool>(); risk.Name.Returns("GetRiskMetrics");
        risk.ExecuteAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<(string, object)>(("{\"tool\":\"GetRiskMetrics\",\"status\":\"unavailable\",\"unavailableReason\":\"No completed risk calculation found for this portfolio.\",\"latestRisk\":null,\"methodology\":{\"var\":{\"method\":\"historical|parametric|monte_carlo\",\"window\":\"lookbackDays\",\"source\":\"Python risk engine output\"}}}", new { })));
        var explain = Substitute.For<IExplainMetricTool>(); explain.Name.Returns("ExplainMetric");
        explain.ExecuteAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<(string, object)>(("{\"tool\":\"ExplainMetric\",\"metric\":\"var\",\"status\":\"ok\",\"methodology\":{\"metric\":\"Value at Risk (VaR)\",\"method\":\"Historical / Parametric / Monte Carlo\",\"window\":\"lookbackDays\",\"source\":\"Python risk engine output (authoritative).\"},\"sourceDocument\":\"RISK_METHODOLOGY.md\"}", new { })));
        var fundamentals = Substitute.For<ICompanyFundamentalsTool>(); fundamentals.Name.Returns("GetCompanyFundamentals");
        var router = BuildRouter(summary, risk, fundamentals, explain);

        var gemini = FakeProvider("gemini", (_, _) => Task.FromResult(new AiCompletionResult("gemini", "gemini-2.5-flash",
            "VaR is not available — No completed risk calculation found for this portfolio. Method: Historical / Parametric / Monte Carlo. Window: lookbackDays. Source: Python risk engine output (authoritative).", new AiUsage(1, 1, 0), TimeSpan.FromMilliseconds(1), false)));
        var groq = FakeProvider("groq", (_, _) => throw new Exception("should not be called"));
        var providerRouter = new AiProviderRouter(new[] { gemini, groq }, new DefaultFallbackPolicy(), NullLogger<AiProviderRouter>.Instance);
        var svc = new AiAskService(providerRouter, router, new InMemoryAiUsageTracker(options), options, NullLogger<AiAskService>.Instance);

        var result = await svc.AskAsync("u1", "o1", new AiAskRequest("explain my VaR", Guid.NewGuid(), "synthetic"));

        result.AgentName.Should().Be("risk_intelligence");
        result.Answer.Should().Contain("not available");
        result.Answer.Should().NotMatchRegex(@"(?<!lookback)\b\d+(?:\.\d+)?\b"); // no numeric metric value; (lookbackDays is words)
    }

    [Fact]
    public async Task EquityResearch_unavailable_fundamentals_returns_plain_message_no_fabricated_price()
    {
        var options = Options.Create(DefaultOptions(freeTier: true));
        var summary = Substitute.For<IPortfolioSummaryTool>(); summary.Name.Returns("GetPortfolioSummary");
        var risk = Substitute.For<IRiskMetricsTool>(); risk.Name.Returns("GetRiskMetrics");
        var fundamentals = Substitute.For<ICompanyFundamentalsTool>(); fundamentals.Name.Returns("GetCompanyFundamentals");
        fundamentals.ExecuteAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<(string, object)>(("{\"tool\":\"GetCompanyFundamentals\",\"symbol\":\"AAPL\",\"status\":\"unavailable\",\"unavailableReason\":\"Fundamentals feed not connected. No stored fundamentals data is available for this symbol.\",\"fundamentalsFeedConnected\":false,\"fundamentals\":null}", new { })));
        var explain = Substitute.For<IExplainMetricTool>(); explain.Name.Returns("ExplainMetric");
        var router = BuildRouter(summary, risk, fundamentals, explain);

        var gemini = FakeProvider("gemini", (_, _) => Task.FromResult(new AiCompletionResult("gemini", "gemini-2.5-flash",
            "Fundamentals for AAPL are unavailable. Fundamentals feed not connected. No stored fundamentals data is available for this symbol.", new AiUsage(1, 1, 0), TimeSpan.FromMilliseconds(1), false)));
        var groq = FakeProvider("groq", (_, _) => throw new Exception("should not be called"));
        var providerRouter = new AiProviderRouter(new[] { gemini, groq }, new DefaultFallbackPolicy(), NullLogger<AiProviderRouter>.Instance);
        var svc = new AiAskService(providerRouter, router, new InMemoryAiUsageTracker(options), options, NullLogger<AiAskService>.Instance);

        var result = await svc.AskAsync("u1", "o1", new AiAskRequest("tell me about AAPL", Guid.NewGuid(), "synthetic"));

        result.AgentName.Should().Be("equity_research");
        result.Answer.Should().Contain("unavailable");
        result.Answer.Should().Contain("Fundamentals feed not connected");
        result.Answer.Should().NotMatchRegex(@"\$\d+|\b\d+\.\d{2}\b"); // no fabricated price/figure
    }

    [Fact]
    public async Task Grounding_rejects_injected_number_for_each_agent()
    {
        var options = Options.Create(DefaultOptions(freeTier: true));

        // Portfolio agent
        await AssertAgentRejectsInjectedNumber(options, "what are my biggest risks?", "portfolio_intelligence",
            summaryJson: "{\"tool\":\"GetPortfolioSummary\",\"holdings\":[{\"ticker\":\"AAPL\",\"weight\":0.6}],\"latestRisk\":{\"result\":{\"var95\":1234.56}}}",
            riskJson: "{\"tool\":\"GetRiskMetrics\",\"status\":\"ok\",\"latestRisk\":{\"result\":{\"var95\":1234.56}},\"methodology\":{}}",
            fundamentalsJson: "{\"tool\":\"GetCompanyFundamentals\",\"status\":\"unavailable\"}",
            explainJson: "{\"tool\":\"ExplainMetric\",\"status\":\"ok\",\"methodology\":{}}",
            injectedAnswer: "Your VaR is 9999.99 and concentration is 0.6.");

        // Risk intelligence agent
        await AssertAgentRejectsInjectedNumber(options, "explain my VaR", "risk_intelligence",
            summaryJson: "{\"tool\":\"GetPortfolioSummary\"}",
            riskJson: "{\"tool\":\"GetRiskMetrics\",\"status\":\"ok\",\"latestRisk\":{\"result\":{\"var95\":1234.56},\"method\":\"historical\",\"lookbackDays\":252,\"marketDataSource\":\"yfinance\"},\"methodology\":{\"var\":{\"method\":\"historical\",\"window\":\"252 days\",\"source\":\"Python risk engine\"}}}",
            fundamentalsJson: "{\"tool\":\"GetCompanyFundamentals\",\"status\":\"unavailable\"}",
            explainJson: "{\"tool\":\"ExplainMetric\",\"metric\":\"var\",\"status\":\"ok\",\"methodology\":{\"method\":\"Historical\",\"window\":\"lookbackDays\",\"source\":\"Python risk engine output (authoritative).\"}}",
            injectedAnswer: "VaR is 9999.99 using Historical method over 252 days from Python risk engine.");

        // Equity research agent
        await AssertAgentRejectsInjectedNumber(options, "tell me about AAPL", "equity_research",
            summaryJson: "{\"tool\":\"GetPortfolioSummary\"}",
            riskJson: "{\"tool\":\"GetRiskMetrics\",\"status\":\"unavailable\"}",
            fundamentalsJson: "{\"tool\":\"GetCompanyFundamentals\",\"symbol\":\"AAPL\",\"status\":\"unavailable\",\"unavailableReason\":\"Fundamentals feed not connected.\",\"fundamentals\":null}",
            explainJson: "{\"tool\":\"ExplainMetric\",\"status\":\"unavailable\"}",
            injectedAnswer: "AAPL trades at 999.99 and revenue is 123.");
    }

    private static async Task AssertAgentRejectsInjectedNumber(IOptions<AiOptions> options, string question, string expectedAgent,
        string summaryJson, string riskJson, string fundamentalsJson, string explainJson, string injectedAnswer)
    {
        var summary = Substitute.For<IPortfolioSummaryTool>(); summary.Name.Returns("GetPortfolioSummary");
        summary.ExecuteAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<(string, object)>((summaryJson, new { })));
        var risk = Substitute.For<IRiskMetricsTool>(); risk.Name.Returns("GetRiskMetrics");
        risk.ExecuteAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<(string, object)>((riskJson, new { })));
        var fundamentals = Substitute.For<ICompanyFundamentalsTool>(); fundamentals.Name.Returns("GetCompanyFundamentals");
        fundamentals.ExecuteAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<(string, object)>((fundamentalsJson, new { })));
        var explain = Substitute.For<IExplainMetricTool>(); explain.Name.Returns("ExplainMetric");
        explain.ExecuteAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<(string, object)>((explainJson, new { })));
        var agentRouter = BuildRouter(summary, risk, fundamentals, explain);

        var gemini = FakeProvider("gemini", (_, _) => Task.FromResult(new AiCompletionResult("gemini", "gemini-2.5-flash", injectedAnswer, new AiUsage(1, 1, 0), TimeSpan.FromMilliseconds(1), false)));
        var groq = FakeProvider("groq", (_, _) => throw new Exception("should not be called"));
        var providerRouter = new AiProviderRouter(new[] { gemini, groq }, new DefaultFallbackPolicy(), NullLogger<AiProviderRouter>.Instance);
        var svc = new AiAskService(providerRouter, agentRouter, new InMemoryAiUsageTracker(options), options, NullLogger<AiAskService>.Instance);

        var act = () => svc.AskAsync("u1", "o1", new AiAskRequest(question, Guid.NewGuid(), "synthetic"));
        (await act.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain("grounding violation");
    }

    [Fact]
    public async Task ExplainMyVaR_routes_to_risk_intelligence_and_cites_method_window_source_and_value()
    {
        var options = Options.Create(DefaultOptions(freeTier: true));
        var summary = Substitute.For<IPortfolioSummaryTool>(); summary.Name.Returns("GetPortfolioSummary");
        var risk = Substitute.For<IRiskMetricsTool>(); risk.Name.Returns("GetRiskMetrics");
        var riskJson = "{\"tool\":\"GetRiskMetrics\",\"status\":\"ok\",\"portfolioName\":\"Demo\",\"latestRisk\":{\"method\":\"historical\",\"lookbackDays\":252,\"confidenceLevel\":0.95,\"timeHorizon\":1,\"marketDataSource\":\"yfinance\",\"marketDataAsOfReference\":\"2026-12-20\",\"result\":{\"var95\":1234.56,\"cvar95\":1500.0}},\"methodology\":{\"var\":{\"metric\":\"VaR/CVaR\",\"method\":\"historical|parametric|monte_carlo (per calculation)\",\"window\":\"lookbackDays from calculation; trading-day returns\",\"source\":\"Python risk engine (authoritative); prices from market-data provider recorded on calculation\"}}}";
        risk.ExecuteAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<(string, object)>((riskJson, new { })));
        var explain = Substitute.For<IExplainMetricTool>(); explain.Name.Returns("ExplainMetric");
        var explainJson = "{\"tool\":\"ExplainMetric\",\"metric\":\"var\",\"status\":\"ok\",\"methodology\":{\"metric\":\"Value at Risk (VaR)\",\"method\":\"Historical / Parametric / Monte Carlo\",\"window\":\"Calculation lookbackDays over trading-day returns\",\"source\":\"Python risk engine output (authoritative). Market data source/as-of recorded on calculation.\"},\"sourceDocument\":\"RISK_METHODOLOGY.md\"}";
        explain.ExecuteAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<(string, object)>((explainJson, new { })));
        var fundamentals = Substitute.For<ICompanyFundamentalsTool>(); fundamentals.Name.Returns("GetCompanyFundamentals");
        var router = BuildRouter(summary, risk, fundamentals, explain);

        var gemini = FakeProvider("gemini", (req, _) =>
        {
            req.TaskKind.Should().Be(AiTaskKind.Complex);
            req.Messages.Should().Contain(m => m.Content.Contains("GetRiskMetrics") && m.Content.Contains("ExplainMetric") && m.Content.Contains("1234.56"));
            return Task.FromResult(new AiCompletionResult("gemini", "gemini-2.5-flash",
                "VaR (Value at Risk) is 1234.56 at 0.95 confidence over 1 day horizon (lookback 252 days). Method: historical (per calculation; historical/parametric/monte_carlo supported). Window: 252 trading-day returns. Source: Python risk engine (authoritative), market data source yfinance (as-of 2026-12-20).", new AiUsage(10, 20, 0), TimeSpan.FromMilliseconds(5), false));
        });
        var groq = FakeProvider("groq", (_, _) => throw new Exception("should not be called"));
        var providerRouter = new AiProviderRouter(new[] { gemini, groq }, new DefaultFallbackPolicy(), NullLogger<AiProviderRouter>.Instance);
        var svc = new AiAskService(providerRouter, router, new InMemoryAiUsageTracker(options), options, NullLogger<AiAskService>.Instance);

        var result = await svc.AskAsync("u1", "o1", new AiAskRequest("explain my VaR", Guid.NewGuid(), "synthetic"));

        result.AgentName.Should().Be("risk_intelligence");
        result.Provider.Should().Be("gemini");
        result.Answer.Should().Contain("1234.56");
        result.Answer.Should().Contain("historical");
        result.Answer.Should().Contain("252");
        result.Answer.Should().Contain("Python risk engine");
        result.ToolResults.Should().NotBeNull();
        result.ToolResults!.Select(t => t.Name).Should().Contain(new[] { "GetRiskMetrics", "ExplainMetric" });
    }
}
