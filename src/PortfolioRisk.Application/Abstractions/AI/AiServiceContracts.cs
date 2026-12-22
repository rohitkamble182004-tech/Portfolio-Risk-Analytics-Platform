namespace PortfolioRisk.Application.Abstractions.AI;

public sealed record AiAskRequest(string Question, Guid PortfolioId, string DataScope = "real");
public sealed record AiAskResponse(string Answer, string Provider, string Model, string ToolName, string ToolResultJson, bool FallbackUsed, string? FallbackReason, string AgentName = "portfolio_intelligence", IReadOnlyList<AgentToolResult>? ToolResults = null);
public sealed record AiUsageRecord(DateTimeOffset AtUtc, string UserId, string Provider, string Model, int PromptTokens, int CompletionTokens, decimal EstimatedCostUsd, long LatencyMs, bool Success, bool FallbackUsed, string? Error = null);

public interface IAiAskService
{
    Task<AiAskResponse> AskAsync(string userId, string organizationId, AiAskRequest request, CancellationToken cancellationToken = default);
}

public interface IAiUsageTracker
{
    Task CheckAndReserveAsync(string userId, int estimatedTokens, CancellationToken cancellationToken = default);
    Task RecordAsync(AiUsageRecord record, CancellationToken cancellationToken = default);
}

public interface IPortfolioSummaryTool
{
    string Name { get; }
    Task<(string Json, object Payload)> ExecuteAsync(string userId, string organizationId, Guid portfolioId, CancellationToken cancellationToken = default);
}
