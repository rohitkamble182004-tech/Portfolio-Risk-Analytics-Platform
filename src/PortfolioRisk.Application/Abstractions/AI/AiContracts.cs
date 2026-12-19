namespace PortfolioRisk.Application.Abstractions.AI;

public enum AiTaskKind
{
    Light = 0,
    Complex = 1,
}

public sealed record AiMessage(string Role, string Content);

public sealed record AiCompletionRequest(
    AiTaskKind TaskKind,
    IReadOnlyList<AiMessage> Messages,
    bool AllowRealUserData,
    string? UserId = null,
    string? OrganizationId = null,
    string? PortfolioId = null,
    int? MaxOutputTokens = null,
    bool RequireJson = false);

public sealed record AiUsage(int PromptTokens, int CompletionTokens, decimal EstimatedCostUsd);

public sealed record AiCompletionResult(
    string Provider,
    string Model,
    string Content,
    AiUsage Usage,
    TimeSpan Latency,
    bool FallbackUsed,
    string? FallbackReason = null);

public sealed record AiModelInfo(string Provider, string ModelId, bool IsFlashClass, DateTimeOffset? CreatedAt = null);

public interface IAIProvider
{
    string ProviderName { get; }
    Task<AiCompletionResult> CompleteAsync(AiCompletionRequest request, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AiModelInfo>> ListModelsAsync(CancellationToken cancellationToken = default);
}

public interface IAIProviderRouter
{
    Task<AiCompletionResult> CompleteAsync(AiCompletionRequest request, CancellationToken cancellationToken = default);
}

public interface IAiTool
{
    string Name { get; }
    Task<string> ExecuteAsync(string userId, string organizationId, string portfolioId, CancellationToken cancellationToken = default);
}
