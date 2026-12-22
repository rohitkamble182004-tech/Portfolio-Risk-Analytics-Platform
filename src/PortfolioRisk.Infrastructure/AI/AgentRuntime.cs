using PortfolioRisk.Application.Abstractions.AI;

namespace PortfolioRisk.Infrastructure.AI;

public sealed class AgentRouter : IAgentRouter
{
    private readonly IReadOnlyList<IAgent> _agents;
    private readonly IAgent _fallback;

    public AgentRouter(IEnumerable<IAgent> agents)
    {
        _agents = agents.ToList();
        _fallback = _agents.First(a => a.Name == "portfolio_intelligence");
    }

    public IAgent Route(string question)
    {
        var q = (question ?? string.Empty).ToLowerInvariant();

        if (ContainsAny(q, "news", "headline", "latest on", "filing", "market update"))
            return Find("market_analyst");

        if (ContainsAny(q, "generate report", "risk report", "portfolio report", "export report", "download report"))
            return Find("report_generator");

        if (ContainsAny(q, "tell me about", "company", "fundamental", "earnings", "balance sheet", "income statement", "valuation") || LooksLikeSymbolQuestion(q))
            return Find("equity_research");

        if (ContainsAny(q, "explain my", "explain the", "what is var", "what is cvar", "what is sharpe", "what is sortino", "what is beta", "what is max drawdown", "methodology", "how is", "why is my var"))
            return Find("risk_intelligence");

        if (ContainsAny(q, "biggest risk", "risk", "portfolio", "holding", "concentration", "allocation", "exposure", "drawdown", "var", "cvar", "sharpe"))
            return Find("portfolio_intelligence");

        return _fallback;
    }

    private IAgent Find(string name) => _agents.FirstOrDefault(a => a.Name == name) ?? _fallback;
    private static bool ContainsAny(string q, params string[] terms) => terms.Any(q.Contains);
    private static bool LooksLikeSymbolQuestion(string q)
    {
        var words = q.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length >= 3 && (words[0] == "about" || (words.Length >= 4 && words[0] == "tell" && words[1] == "me" && words[2] == "about")))
        {
            var last = words[^1].Trim('?', '.', ',');
            return last.Length is >= 1 and <= 6 && last.All(char.IsLetter);
        }
        return false;
    }
}

internal static class AgentPrompts
{
    public const string Portfolio = "You are the Portfolio Intelligence agent. Answer using ONLY the provided tool JSON. Do not invent numbers, tickers, or facts. Cite specific values (VaR/CVaR/concentration/weights/top holdings) from tool output. If a metric is unavailable, say 'not available' and include the reason from the tool output; never guess a number.";
    public const string Risk = "You are the Risk Intelligence agent. Answer using ONLY the provided tool JSON. Do not invent numbers. You MUST cite the metric's method, window/lookback, and source from the tool payload when explaining a metric. If the asked metric is unavailable or missing, say 'not available — <reason>' and never provide a number.";
    public const string Equity = "You are the Equity Research agent. Answer using ONLY the provided tool JSON. Do not fabricate fundamentals, prices, or figures. If fundamentals are unavailable, say so plainly and state the reason from tool output; do not substitute training knowledge for any price/figure.";
}

public sealed class PortfolioIntelligenceAgent : IAgent
{
    private readonly IPortfolioSummaryTool _summary;
    private readonly IRiskMetricsTool _risk;
    public PortfolioIntelligenceAgent(IPortfolioSummaryTool summary, IRiskMetricsTool risk) { _summary = summary; _risk = risk; }
    public string Name => "portfolio_intelligence";
    public IReadOnlyList<string> RequiredTools => [_summary.Name, _risk.Name];
    public string SystemPrompt => AgentPrompts.Portfolio;
    public AiTaskKind ClassifyTask(string question) => AiTaskKind.Complex;
    public async Task<AgentAnswer> PrepareAsync(AgentContext context, CancellationToken cancellationToken = default)
    {
        var (summaryJson, _) = await _summary.ExecuteAsync(context.UserId, context.OrganizationId, context.PortfolioId, cancellationToken);
        var (riskJson, _) = await _risk.ExecuteAsync(context.UserId, context.OrganizationId, context.PortfolioId, cancellationToken);
        return new AgentAnswer(Name, string.Empty,
            [new AgentToolResult(_summary.Name, summaryJson), new AgentToolResult(_risk.Name, riskJson)],
            ClassifyTask(context.Question));
    }
}

public sealed class RiskIntelligenceAgent : IAgent
{
    private readonly IRiskMetricsTool _risk;
    private readonly IExplainMetricTool _explain;
    public RiskIntelligenceAgent(IRiskMetricsTool risk, IExplainMetricTool explain) { _risk = risk; _explain = explain; }
    public string Name => "risk_intelligence";
    public IReadOnlyList<string> RequiredTools => [_risk.Name, _explain.Name];
    public string SystemPrompt => AgentPrompts.Risk;
    public AiTaskKind ClassifyTask(string question) => AiTaskKind.Complex;
    public async Task<AgentAnswer> PrepareAsync(AgentContext context, CancellationToken cancellationToken = default)
    {
        var (riskJson, _) = await _risk.ExecuteAsync(context.UserId, context.OrganizationId, context.PortfolioId, cancellationToken);
        var metric = InferMetric(context.Question);
        var (explainJson, _) = await _explain.ExecuteAsync(metric, cancellationToken);
        return new AgentAnswer(Name, string.Empty,
            [new AgentToolResult(_risk.Name, riskJson), new AgentToolResult(_explain.Name, explainJson)],
            ClassifyTask(context.Question));
    }
    internal static string InferMetric(string question)
    {
        var q = (question ?? string.Empty).ToLowerInvariant();
        if (q.Contains("cvar") || q.Contains("expected shortfall")) return "cvar";
        if (q.Contains("var")) return "var";
        if (q.Contains("sharpe")) return "sharpe";
        if (q.Contains("sortino")) return "sortino";
        if (q.Contains("beta")) return "beta";
        if (q.Contains("drawdown")) return "max_drawdown";
        return "var";
    }
}

public sealed class EquityResearchAgent : IAgent
{
    private readonly ICompanyFundamentalsTool _fundamentals;
    public EquityResearchAgent(ICompanyFundamentalsTool fundamentals) { _fundamentals = fundamentals; }
    public string Name => "equity_research";
    public IReadOnlyList<string> RequiredTools => [_fundamentals.Name];
    public string SystemPrompt => AgentPrompts.Equity;
    public AiTaskKind ClassifyTask(string question) => AiTaskKind.Complex;
    public async Task<AgentAnswer> PrepareAsync(AgentContext context, CancellationToken cancellationToken = default)
    {
        var symbol = InferSymbol(context.Question);
        var (json, _) = await _fundamentals.ExecuteAsync(context.UserId, context.OrganizationId, symbol, cancellationToken);
        return new AgentAnswer(Name, string.Empty,
            [new AgentToolResult(_fundamentals.Name, json)],
            ClassifyTask(context.Question));
    }
    internal static string InferSymbol(string question)
    {
        var tokens = (question ?? string.Empty).Replace("?", " ").Replace(",", " ").Replace(".", " ")
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var upper = tokens.LastOrDefault(t => t.Length is >= 1 and <= 6 && t.All(char.IsLetter) && t.ToUpperInvariant() == t);
        if (upper is not null) return upper.ToUpperInvariant();
        var last = tokens.LastOrDefault(t => t.Length is >= 1 and <= 10 && t.All(char.IsLetter));
        return (last ?? "UNKNOWN").ToUpperInvariant();
    }
}

public sealed class MarketAnalystAgent : IAgent
{
    private readonly INewsTool _news;
    public MarketAnalystAgent(INewsTool news) { _news = news; }
    public string Name => "market_analyst";
    public IReadOnlyList<string> RequiredTools => [_news.Name];
    public string SystemPrompt => "You are the Market Analyst agent. Answer using ONLY the provided tool JSON. Cite source and published date for every claim. If status is unavailable or headlines are empty, say 'no recent news available' and include the reason. No price predictions. No buy/sell advice. Do not fabricate headlines or dates.";
    public AiTaskKind ClassifyTask(string question) => AiTaskKind.Light;
    public async Task<AgentAnswer> PrepareAsync(AgentContext context, CancellationToken cancellationToken = default)
    {
        var symbol = EquityResearchAgent.InferSymbol(context.Question);
        var (json, _) = await _news.ExecuteAsync(symbol, cancellationToken);
        return new AgentAnswer(Name, string.Empty, [new AgentToolResult(_news.Name, json)], ClassifyTask(context.Question));
    }
}

public sealed class ReportGeneratorAgent : IAgent
{
    private readonly IPortfolioSummaryTool _summary;
    private readonly IRiskMetricsTool _risk;
    public ReportGeneratorAgent(IPortfolioSummaryTool summary, IRiskMetricsTool risk) { _summary = summary; _risk = risk; }
    public string Name => "report_generator";
    public IReadOnlyList<string> RequiredTools => [_summary.Name, _risk.Name];
    public string SystemPrompt => "You are the Report Generator agent. Compose a portfolio risk summary using ONLY the provided tool JSON. Output sections: Overview, Top Risks, Concentration, VaR/CVaR (with method tags). Every figure must come from tool output. If a metric is unavailable, render 'not available' with the reason; never invent a number. No buy/sell advice.";
    public AiTaskKind ClassifyTask(string question) => AiTaskKind.Complex;
    public async Task<AgentAnswer> PrepareAsync(AgentContext context, CancellationToken cancellationToken = default)
    {
        var (summaryJson, _) = await _summary.ExecuteAsync(context.UserId, context.OrganizationId, context.PortfolioId, cancellationToken);
        var (riskJson, _) = await _risk.ExecuteAsync(context.UserId, context.OrganizationId, context.PortfolioId, cancellationToken);
        return new AgentAnswer(Name, string.Empty,
            [new AgentToolResult(_summary.Name, summaryJson), new AgentToolResult(_risk.Name, riskJson)],
            ClassifyTask(context.Question));
    }
}

public sealed class NotEnabledAgent : IAgent
{
    public NotEnabledAgent(string name) { Name = name; }
    public string Name { get; }
    public IReadOnlyList<string> RequiredTools => Array.Empty<string>();
    public string SystemPrompt => "Not enabled.";
    public AiTaskKind ClassifyTask(string question) => AiTaskKind.Light;
    public Task<AgentAnswer> PrepareAsync(AgentContext context, CancellationToken cancellationToken = default)
    {
        var json = System.Text.Json.JsonSerializer.Serialize(new { tool = "none", status = "not_enabled", agent = Name, message = $"{Name} is not enabled in M7." });
        return Task.FromResult(new AgentAnswer(Name, $"{Name} is not enabled in M7.", [new AgentToolResult("none", json)], AiTaskKind.Light));
    }
}
