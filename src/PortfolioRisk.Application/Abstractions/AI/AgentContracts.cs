namespace PortfolioRisk.Application.Abstractions.AI;

public sealed record AgentContext(
    string UserId,
    string OrganizationId,
    Guid PortfolioId,
    string Question,
    string DataScope,
    bool AllowRealUserData);

public sealed record AgentToolResult(string Name, string Json);

public sealed record AgentAnswer(
    string AgentName,
    string Answer,
    IReadOnlyList<AgentToolResult> ToolResults,
    AiTaskKind TaskKind);

public interface IAgent
{
    string Name { get; }
    IReadOnlyList<string> RequiredTools { get; }
    AiTaskKind ClassifyTask(string question);
    string SystemPrompt { get; }
    Task<AgentAnswer> PrepareAsync(AgentContext context, CancellationToken cancellationToken = default);
}

public interface IAgentRouter
{
    IAgent Route(string question);
}

public interface IRiskMetricsTool
{
    string Name { get; }
    Task<(string Json, object Payload)> ExecuteAsync(string userId, string organizationId, Guid portfolioId, CancellationToken cancellationToken = default);
}

public interface ICompanyFundamentalsTool
{
    string Name { get; }
    Task<(string Json, object Payload)> ExecuteAsync(string userId, string organizationId, string symbol, CancellationToken cancellationToken = default);
}

public interface IExplainMetricTool
{
    string Name { get; }
    Task<(string Json, object Payload)> ExecuteAsync(string metricName, CancellationToken cancellationToken = default);
}

public interface INewsTool
{
    string Name { get; }
    Task<(string Json, object Payload)> ExecuteAsync(string symbol, CancellationToken cancellationToken = default);
}
