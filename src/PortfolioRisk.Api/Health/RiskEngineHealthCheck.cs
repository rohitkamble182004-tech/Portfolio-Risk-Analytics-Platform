using System.Diagnostics;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using PortfolioRisk.Api.Middleware;
using PortfolioRisk.Application.Abstractions.Risk;

namespace PortfolioRisk.Api.Health;

public sealed class RiskEngineHealthCheck : IHealthCheck
{
    public const string Name = "python_risk_engine";
    public const string ReadyTag = "ready";

    private readonly IRiskEngineClient _riskEngineClient;
    private readonly RiskEngineOptions _options;
    private readonly ILogger<RiskEngineHealthCheck> _logger;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public RiskEngineHealthCheck(
        IRiskEngineClient riskEngineClient,
        RiskEngineOptions options,
        ILogger<RiskEngineHealthCheck> logger,
        IHttpContextAccessor httpContextAccessor)
    {
        _riskEngineClient = riskEngineClient;
        _options = options;
        _logger = logger;
        _httpContextAccessor = httpContextAccessor;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var timeout = TimeSpan.FromSeconds(Math.Max(1, _options.HealthTimeoutSeconds));
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeout);

        var correlationId = CorrelationIdMiddleware.GetCorrelationId(_httpContextAccessor.HttpContext);
        var requestId = _httpContextAccessor.HttpContext?.TraceIdentifier ?? Guid.NewGuid().ToString("N");
        var organizationId = string.Empty; // no tenant in Phase 2; tracing placeholder only, never trusted for authorization
        var data = new Dictionary<string, object>
        {
            ["correlationId"] = correlationId,
            ["traceId"] = Activity.Current?.TraceId.ToString() ?? requestId,
        };

        try
        {
            var result = await _riskEngineClient.CheckEngineHealthAsync(requestId, correlationId, organizationId, timeoutCts.Token);
            data["engineVersion"] = result.EngineVersion;
            data["numpyOk"] = result.NumpyOk;
            data["pandasOk"] = result.PandasOk;
            data["scipyOk"] = result.ScipyOk;
            data["legacyAnalyticsAvailable"] = result.LegacyAnalyticsAvailable;

            if (result.Warnings.Count > 0)
            {
                data["warningsCount"] = result.Warnings.Count; // don't expose provider internals; details stay in logs
            }

            return result.IsAvailable
                ? HealthCheckResult.Healthy("Python risk engine is responding.", data)
                : HealthCheckResult.Degraded("Python risk engine responded but one or more calculation components are unavailable.", data: data);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return HealthCheckResult.Unhealthy("Health check was cancelled.", data: data);
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning("Risk engine health check timed out. CorrelationId={CorrelationId}", correlationId);
            return HealthCheckResult.Unhealthy("Python risk engine health check timed out.", data: data);
        }
        catch (Exception exception)
        {
            // Log internally, never leak connection strings, stack traces, or provider errors.
            _logger.LogWarning(
                "Risk engine health check failed. CorrelationId={CorrelationId} ExceptionType={ExceptionType} ExceptionMessage={ExceptionMessage}",
                correlationId,
                exception.GetType().Name,
                SensitiveDataRedactor.Redact(exception.Message));
            return HealthCheckResult.Unhealthy("Python risk engine is unavailable.", data: data);
        }
    }
}
