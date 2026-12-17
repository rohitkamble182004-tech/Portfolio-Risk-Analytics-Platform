namespace PortfolioRisk.Application.Abstractions.Risk;

/// <summary>Application port; no gRPC or infrastructure types cross this boundary.</summary>
public interface IRiskEngineClient
{
    Task<RiskEngineHealthResult> CheckEngineHealthAsync(
        string requestId,
        string correlationId,
        string organizationId,
        CancellationToken cancellationToken = default);
}

public sealed record RiskEngineHealthResult(
    bool IsAvailable,
    string EngineVersion,
    bool NumpyOk,
    bool PandasOk,
    bool ScipyOk,
    bool LegacyAnalyticsAvailable,
    IReadOnlyList<string> Warnings);
