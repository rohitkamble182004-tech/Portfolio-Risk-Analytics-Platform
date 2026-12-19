using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PortfolioRisk.Application.Abstractions.AI;

namespace PortfolioRisk.Infrastructure.AI;

public sealed class AiAskService : IAiAskService
{
    private readonly IAIProviderRouter _router;
    private readonly IPortfolioSummaryTool _tool;
    private readonly IAiUsageTracker _usage;
    private readonly AiOptions _options;
    private readonly ILogger<AiAskService> _logger;

    public AiAskService(IAIProviderRouter router, IPortfolioSummaryTool tool, IAiUsageTracker usage, IOptions<AiOptions> options, ILogger<AiAskService> logger)
    {
        _router = router;
        _tool = tool;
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

        // Tool is the ONLY data path. LLM never queries DB.
        var (toolJson, _) = await _tool.ExecuteAsync(userId, organizationId, request.PortfolioId, cancellationToken);
        var taskKind = Classify(request.Question);

        await _usage.CheckAndReserveAsync(userId, estimatedTokens: 1200, cancellationToken);

        var prompt = new List<AiMessage>
        {
            new("system", "You are a portfolio risk assistant. Answer using ONLY the provided tool JSON. Do not invent numbers, tickers, or facts. If data is missing, say so. Cite the specific values you used (VaR, concentration, top holdings) from the tool output."),
            new("user", $"Question: {request.Question}\n\nToolName: {_tool.Name}\nToolOutputJson:\n{toolJson}")
        };

        var started = DateTimeOffset.UtcNow;
        try
        {
            var result = await _router.CompleteAsync(new AiCompletionRequest(
                TaskKind: taskKind,
                Messages: prompt,
                AllowRealUserData: isSynthetic,
                UserId: userId,
                OrganizationId: organizationId,
                PortfolioId: request.PortfolioId.ToString(),
                MaxOutputTokens: _options.Guards.MaxOutputTokens,
                RequireJson: false), cancellationToken);

            var answer = result.Content ?? string.Empty;
            ValidateGrounding(answer, toolJson);

            await _usage.RecordAsync(new AiUsageRecord(started, userId, result.Provider, result.Model, result.Usage.PromptTokens, result.Usage.CompletionTokens, result.Usage.EstimatedCostUsd, (long)result.Latency.TotalMilliseconds, true, result.FallbackUsed), cancellationToken);
            return new AiAskResponse(answer, result.Provider, result.Model, _tool.Name, toolJson, result.FallbackUsed, result.FallbackReason);
        }
        catch (Exception ex)
        {
            await _usage.RecordAsync(new AiUsageRecord(started, userId, "unknown", "unknown", 0, 0, 0, (long)(DateTimeOffset.UtcNow - started).TotalMilliseconds, false, false, ex.GetType().Name), cancellationToken);
            throw;
        }
    }

    internal static AiTaskKind Classify(string question)
    {
        var q = question.ToLowerInvariant();
        string[] light = ["classify", "summarize", "summary", "extract", "list", "headline", "short"];
        if (light.Any(k => q.Contains(k))) return AiTaskKind.Light;
        return AiTaskKind.Complex; // default safe: reasoning/risk explanation goes to Gemini
    }

    public static void ValidateGrounding(string answer, string toolJson)
    {
        // Reject/repair unsupported numeric claims: every numeric token in answer must appear in tool JSON.
        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Regex.Matches(toolJson, @"-?\d+(?:\.\d+)?"))
            allowed.Add(NormalizeNumber(m.Value));

        foreach (Match m in Regex.Matches(answer, @"-?\d+(?:\.\d+)?"))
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
}
