using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PortfolioRisk.Application.Abstractions.AI;

namespace PortfolioRisk.Infrastructure.AI;

public sealed class AiAskService : IAiAskService
{
    private readonly IAIProviderRouter _router;
    private readonly IAgentRouter _agentRouter;
    private readonly IAiUsageTracker _usage;
    private readonly AiOptions _options;
    private readonly ILogger<AiAskService> _logger;

    public AiAskService(IAIProviderRouter router, IPortfolioSummaryTool tool, IAiUsageTracker usage, IOptions<AiOptions> options, ILogger<AiAskService> logger)
        : this(router, new AgentRouter(new IAgent[]
        {
            new PortfolioIntelligenceAgent(tool, new UnavailableRiskMetricsTool()),
            new RiskIntelligenceAgent(new UnavailableRiskMetricsTool(), new ExplainMetricTool()),
            new EquityResearchAgent(new UnavailableCompanyFundamentalsTool()),
            new NotEnabledAgent("market_analyst"),
            new NotEnabledAgent("report_generator"),
        }), usage, options, logger)
    { }

    public AiAskService(IAIProviderRouter router, IAgentRouter agentRouter, IAiUsageTracker usage, IOptions<AiOptions> options, ILogger<AiAskService> logger)
    {
        _router = router;
        _agentRouter = agentRouter;
        _usage = usage;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<AiAskResponse> AskAsync(string userId, string organizationId, AiAskRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Question))
            throw new ArgumentException("Question is required.");
        if (request.PortfolioId == Guid.Empty)
            throw new ArgumentException("PortfolioId is required.");

        var scope = (request.DataScope ?? "real").Trim().ToLowerInvariant();
        var isSynthetic = scope is "synthetic" or "dev" or "demo";
        if ((_options.Gemini.FreeTier || _options.Groq.FreeTier) && !isSynthetic)
        {
            throw new InvalidOperationException("AI free-tier guard: real user portfolio data is blocked when Ai:*:FreeTier=true. Use dataScope='synthetic' or 'dev' (non-production/demo data) or disable FreeTier for an approved paid/no-training deployment.");
        }

        var agent = _agentRouter.Route(request.Question);
        var agentContext = new AgentContext(userId, organizationId, request.PortfolioId, request.Question, scope, isSynthetic);
        var prepared = await agent.PrepareAsync(agentContext, cancellationToken);

        // Not-enabled stubs: deterministic answer, no LLM call.
        if (agent is NotEnabledAgent)
        {
            var stubTool = prepared.ToolResults.FirstOrDefault()?.Json ?? "{}";
            return new AiAskResponse(prepared.Answer, "none", "none", prepared.ToolResults.FirstOrDefault()?.Name ?? "none", stubTool, false, null, agent.Name, prepared.ToolResults);
        }

        await _usage.CheckAndReserveAsync(userId, estimatedTokens: 1200, cancellationToken);

        var toolOutputUnion = string.Join("\n\n", prepared.ToolResults.Select(t => $"ToolName: {t.Name}\nToolOutputJson:\n{t.Json}"));
        var prompt = new List<AiMessage>
        {
            new("system", agent.SystemPrompt),
            new("user", $"Question: {request.Question}\n\n{toolOutputUnion}")
        };

        var started = DateTimeOffset.UtcNow;
        try
        {
            var result = await _router.CompleteAsync(new AiCompletionRequest(
                TaskKind: prepared.TaskKind,
                Messages: prompt,
                AllowRealUserData: isSynthetic,
                UserId: userId,
                OrganizationId: organizationId,
                PortfolioId: request.PortfolioId.ToString(),
                MaxOutputTokens: _options.Guards.MaxOutputTokens,
                RequireJson: false), cancellationToken);

            var answer = result.Content ?? string.Empty;
            ValidateGroundingAgainstToolOutputs(answer, prepared.ToolResults.Select(t => t.Json).ToList());

            await _usage.RecordAsync(new AiUsageRecord(started, userId, result.Provider, result.Model, result.Usage.PromptTokens, result.Usage.CompletionTokens, result.Usage.EstimatedCostUsd, (long)result.Latency.TotalMilliseconds, true, result.FallbackUsed), cancellationToken);
            var primaryTool = prepared.ToolResults.FirstOrDefault();
            return new AiAskResponse(answer, result.Provider, result.Model, primaryTool?.Name ?? "none", primaryTool?.Json ?? "{}", result.FallbackUsed, result.FallbackReason, agent.Name, prepared.ToolResults);
        }
        catch (Exception ex)
        {
            await _usage.RecordAsync(new AiUsageRecord(started, userId, "unknown", "unknown", 0, 0, 0, (long)(DateTimeOffset.UtcNow - started).TotalMilliseconds, false, false, ex.GetType().Name), cancellationToken);
            throw;
        }
    }

    // Backward-compatible: validates against a single tool JSON.
    public static void ValidateGrounding(string answer, string toolJson) =>
        ValidateGroundingAgainstToolOutputs(answer, new[] { toolJson });

    public static void ValidateGroundingAgainstToolOutputs(string answer, IReadOnlyList<string> toolJsonOutputs)
    {
        // Reject/repair unsupported numeric claims: every numeric token in answer must appear in union of tool outputs.
        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var json in toolJsonOutputs)
        {
            foreach (Match m in Regex.Matches(json ?? string.Empty, @"-?\d+(?:\.\d+)?"))
                allowed.Add(NormalizeNumber(m.Value));
        }

        foreach (Match m in Regex.Matches(answer ?? string.Empty, @"-?\d+(?:\.\d+)?"))
        {
            var token = NormalizeNumber(m.Value);
            if (allowed.Contains(token)) continue;
            // allow common formatting variants
            if (allowed.Any(a => a.StartsWith(token, StringComparison.Ordinal) || token.StartsWith(a, StringComparison.Ordinal))) continue;
            throw new InvalidOperationException($"AI grounding violation: answer contains numeric claim '{m.Value}' not present in tool output.");
        }
    }

    private static string NormalizeNumber(string value)
    {
        if (decimal.TryParse(value, out var d)) return d.ToString("0.############");
        return value.Trim();
    }

    private sealed class UnavailableRiskMetricsTool : IRiskMetricsTool
    {
        public string Name => "GetRiskMetrics";
        public Task<(string Json, object Payload)> ExecuteAsync(string userId, string organizationId, Guid portfolioId, CancellationToken cancellationToken = default)
        {
            var payload = new { tool = Name, status = "unavailable", unavailableReason = "Risk metrics tool not wired in this context." };
            return Task.FromResult((JsonSerializer.Serialize(payload), (object)payload));
        }
    }

    private sealed class UnavailableCompanyFundamentalsTool : ICompanyFundamentalsTool
    {
        public string Name => "GetCompanyFundamentals";
        public Task<(string Json, object Payload)> ExecuteAsync(string userId, string organizationId, string symbol, CancellationToken cancellationToken = default)
        {
            var payload = new { tool = Name, symbol, status = "unavailable", unavailableReason = "Fundamentals feed not connected." };
            return Task.FromResult((JsonSerializer.Serialize(payload), (object)payload));
        }
    }
}
