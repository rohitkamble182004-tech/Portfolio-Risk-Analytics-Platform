using System.Globalization;
using System.Text.Json;
using PortfolioRisk.Application.AsyncProcessing;
using PortfolioRisk.Domain;
using PortfolioRisk.Domain.AsyncProcessing;
using PortfolioRisk.Domain.Identity;
using PortfolioRisk.Domain.RiskManagement;

namespace PortfolioRisk.Application.RiskManagement;

public sealed class RiskLimitEvaluationService(
    IRiskLimitRepository repository,
    RiskMonitoringMetrics? monitoring = null)
{
    private readonly RiskMonitoringMetrics _monitoring = monitoring ?? RiskMonitoringMetrics.Shared;

    public async Task EvaluateAsync(RiskHistory history, RiskCalculation calculation, string? traceContext = null, string? traceParent = null, string? traceState = null, CancellationToken cancellationToken = default)
    {
        var evaluatedAt = DateTimeOffset.UtcNow;
        try
        {
            var limits = await repository.ListForEvaluationAsync(history.OrganizationId, history.PortfolioId, evaluatedAt, cancellationToken);
            var applicable = limits.Where(limit => limit.AppliesTo(history.OrganizationId, history.PortfolioId, evaluatedAt)).ToList();
            _monitoring.RiskLimitEvaluation(history.CalculationType, "started", null);
            if (history.PortfolioId is not { } portfolioId)
            {
                _monitoring.RiskLimitEvaluation(history.CalculationType, "no_portfolio", null);
                return;
            }

            foreach (var limit in applicable)
            {
                try
                {
                    var metric = string.IsNullOrWhiteSpace(limit.Metric) ? RiskLimitMetrics.DefaultFor(limit.LimitType) : limit.Metric;
                    if (!TryReadMetric(history, calculation, metric, out var actualValue))
                    {
                        // Metric absence is explicit non-breach + evaluation metric, never invented numeric output.
                        _monitoring.RiskLimitEvaluation(history.CalculationType, "metric_unavailable", null, metric, limit.LimitType);
                        continue;
                    }

                    if (!limit.IsBreached(actualValue))
                    {
                        _monitoring.RiskLimitEvaluation(history.CalculationType, "clear", limit.Severity, metric, limit.LimitType);
                        continue;
                    }

                    var keyPreview = BreachKey(limit, history, metric);
                    if (await repository.BreachExistsAsync(limit.OrganizationId, keyPreview, cancellationToken))
                    {
                        _monitoring.RiskLimitEvaluation(history.CalculationType, "duplicate", limit.Severity, metric, limit.LimitType);
                        continue;
                    }

                    var safeMessage = string.Create(
                        CultureInfo.InvariantCulture,
                        $"{limit.Name}: {metric} {actualValue:G17} {limit.ComparisonOperator} {limit.Threshold:G17}");
                    var breach = RiskLimitBreach.Create(limit, history, metric, actualValue, safeMessage, evaluatedAt);
                    repository.AddBreach(breach);
                    repository.AddAudit(new AuditEvent(
                        "risk.limit.breached",
                        nameof(RiskLimitBreach),
                        breach.Id.ToString(),
                        breach.OrganizationId,
                        breach.InitiatingUserId,
                        CorrelationId: breach.CorrelationId,
                        TraceId: breach.TraceId,
                        PayloadJson: MessageSerialization.Serialize(new Dictionary<string, object?>
                        {
                            ["riskLimitId"] = breach.RiskLimitId,
                            ["breachId"] = breach.Id,
                            ["limitType"] = breach.LimitType,
                            ["metric"] = breach.Metric,
                            ["severity"] = breach.Severity,
                            ["failureCode"] = breach.FailureCode,
                        }),
                        OccurredAtUtc: evaluatedAt));
                    repository.AddOutboxMessage(BreachOutbox(breach, traceContext, traceParent, traceState)); // extension implemented by `EfCoreRiskLimitRepository`
                    await repository.SaveChangesAsync(cancellationToken);
                    _monitoring.RiskLimitBreach(limit.LimitType, metric, limit.Severity, breach.Scope, breach.CalculationType, "recorded");
                    _monitoring.RiskLimitEvaluation(history.CalculationType, "breached", limit.Severity, metric, limit.LimitType);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                catch (Exception exception)
                {
                    // Per-limit failure cannot block risk output; failure is counted + safe audit + returned result unaffected.
                    _monitoring.RiskLimitEvaluation(history.CalculationType, "failed", null, limit.Metric, limit.LimitType, exception.GetType().Name);
                    await AddFailureAuditSafeAsync(history, limit, exception, cancellationToken);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; } // shutdown/caller cancellation still propagates internally, but `RiskApplicationService` shields output
        catch (Exception exception)
        {
            _monitoring.RiskLimitEvaluation(history.CalculationType, "failed", null, failureCode: exception.GetType().Name);
            await AddFailureAuditSafeAsync(history, null, exception, cancellationToken);
        }
    }

    public static OutboxMessage BreachOutbox(RiskLimitBreach breach, string? traceContext, string? traceParent, string? traceState)
    {
        var payload = new RiskLimitBreachedEvent(
            breach.OrganizationId,
            breach.PortfolioId,
            breach.RequestId,
            breach.CorrelationId,
            breach.TraceId,
            breach.IdempotencyKey,
            breach.LimitName,
            breach.OccurredAtUtc,
            traceParent ?? breach.TraceParent,
            traceState ?? breach.TraceState,
            RiskLimitId: breach.RiskLimitId,
            BreachId: breach.Id,
            RiskHistoryId: breach.RiskHistoryId,
            SourceRiskCalculationId: breach.SourceRiskCalculationId,
            InitiatingUserId: breach.InitiatingUserId,
            LimitType: breach.LimitType,
            Metric: breach.Metric,
            ActualValue: breach.ActualValue,
            Threshold: breach.Threshold,
            ComparisonOperator: breach.ComparisonOperator,
            Severity: breach.Severity,
            Scope: breach.Scope,
            SafeMessage: breach.SafeMessage,
            FailureCode: breach.FailureCode,
            TraceContext: traceContext ?? breach.TraceContext);
        var payloadJson = MessageSerialization.Serialize(payload);
        return OutboxMessage.Create(
            breach.OrganizationId,
            breach.PortfolioId,
            aggregateId: breach.Id,
            requestId: breach.RequestId,
            correlationId: breach.CorrelationId,
            traceId: breach.TraceId,
            traceParent: traceParent ?? breach.TraceParent,
            traceState: traceState ?? breach.TraceState,
            messageType: nameof(RiskLimitBreachedEvent),
            routingKey: RabbitMqContracts.RoutingRiskLimitBreached,
            schemaVersion: MessageSchema.Version,
            payloadJson: payloadJson,
            payloadHash: MessageSerialization.Sha256(payloadJson),
            idempotencyKey: breach.IdempotencyKey,
            createdAtUtc: evaluatedAtSafe(breach.OccurredAtUtc),
            traceContext: traceContext ?? breach.TraceContext);
    }

    private static DateTimeOffset evaluatedAtSafe(DateTimeOffset value) => value.ToUniversalTime();

    private static string BreachKey(RiskLimit limit, RiskHistory history, string metric) =>
        $"risk.limit.breached:{history.OrganizationId:D}:{history.PortfolioId!.Value:D}:{history.SourceRiskCalculationId:D}:{limit.Id:D}:{metric}";

    private static bool TryReadMetric(RiskHistory history, RiskCalculation calculation, string metric, out decimal value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(metric)) return false;
        using var resultDoc = TryDocument(history.ResultSnapshotJson);
        if (resultDoc is null) return false;
        var root = resultDoc.RootElement;

        // Simulation shape.
        if (TryGetPath(root, metric, out var direct)) return TryDecimal(direct, out value);
        if (TryGetPath(root, "$." + metric, out var jsonPath)) return TryDecimal(jsonPath, out value); // defensive, not LLM calculation
        if (TryGetPath(root, "varDollar", out var varDollar) && metric == RiskLimitMetrics.VaRDollar) return TryDecimal(varDollar, out value);
        if (TryGetPath(root, "cvarDollar", out var cvarDollar) && metric == RiskLimitMetrics.CVaRDollar) return TryDecimal(cvarDollar, out value);

        // Historical / parametric / monte-carlo `RiskMetrics`.
        if (metric == RiskLimitMetrics.VaRDollar && TryGetPath(root, "var.varDollar", out var vaRDollar)) return TryDecimal(vaRDollar, out value);
        if (metric == RiskLimitMetrics.CVaRDollar && TryGetPath(root, "cvar.cvarDollar", out var cvaRDollar)) return TryDecimal(cvaRDollar, out value);
        if (metric == RiskLimitMetrics.VaRPercent && TryGetPath(root, "var.varPct", out var varPct)) return TryDecimal(varPct, out value);
        if (metric == RiskLimitMetrics.CVaRPercent && TryGetPath(root, "cvar.cvarPct", out var cvarPct)) return TryDecimal(cvarPct, out value);
        if (metric == RiskLimitMetrics.AnnualizedVolatility && TryGetPath(root, "annualizedVolatility", out var volatility)) return TryDecimal(volatility, out value);
        if (metric == RiskLimitMetrics.MaxDrawdown && TryGetPath(root, "maxDrawdown", out var drawdown)) return TryDecimal(drawdown, out value);
        if (metric == RiskLimitMetrics.Concentration || metric == RiskLimitMetrics.Concentration.ToLowerInvariant()) return TryReadConcentration(calculation, out value);
        if (metric == RiskLimitMetrics.Exposure || metric == RiskLimitMetrics.Exposure.ToLowerInvariant()) return TryReadExposure(calculation, out value);
        if (metric == "exposure" && TryGetPath(root, "initialValue", out var initialValue)) return TryDecimal(initialValue, out value); // simulation exposure fallback
        return TryReadCustomMetric(root, metric, out value);
    }

    private static bool TryReadConcentration(RiskCalculation calculation, out decimal value)
    {
        value = 0;
        using var doc = TryDocument(calculation.HoldingsWeightsSnapshotJson); if (doc is null) return false;
        var max = EnumerateWeights(doc.RootElement).Select(Math.Abs).DefaultIfEmpty(0m).Max(); if (max == 0m) return false; value = max; return true;
    }

    private static bool TryReadExposure(RiskCalculation calculation, out decimal value)
    {
        value = 0;
        using var doc = TryDocument(calculation.HoldingsWeightsSnapshotJson);
        var sumWeights = doc is null ? 1m : EnumerateWeights(doc.RootElement).Select(Math.Abs).Sum(); if (sumWeights <= 0m) sumWeights = 1m;
        value = calculation.PortfolioValue * sumWeights; return calculation.PortfolioValue > 0m;
    }

    private static IEnumerable<decimal> EnumerateWeights(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Number && item.TryGetDecimal(out var weight)) yield return weight;
                else if (item.ValueKind == JsonValueKind.Object && TryGetProperty(item, "weight", out var weightProperty) && TryDecimal(weightProperty, out var objectWeight)) yield return objectWeight;
            }
        }
    }

    private static bool TryReadCustomMetric(JsonElement root, string metric, out decimal value)
    {
        value = 0;
        var normalized = metric.StartsWith("$.", StringComparison.Ordinal) ? metric[2..] : metric;
        return TryGetPath(root, normalized, out var custom) && TryDecimal(custom, out value);
    }

    private static bool TryGetPath(JsonElement element, string path, out JsonElement value)
    {
        value = default;
        if (string.IsNullOrWhiteSpace(path)) return false;
        var parts = path.StartsWith("$.", StringComparison.Ordinal) ? path[2..].Split('.') : path.Split('.');
        var current = element;
        foreach (var part in parts)
        {
            if (current.ValueKind != JsonValueKind.Object || !TryGetProperty(current, part, out current)) return false;
        }
        value = current; return true;
    }

    private static bool TryGetProperty(JsonElement element, string name, out JsonElement value)
    {
        if (element.TryGetProperty(name, out value)) return true;
        var pascal = char.ToUpperInvariant(name[0]) + name[1..]; if (element.TryGetProperty(pascal, out value)) return true;
        var camel = name.Length == 0 ? name : char.ToLowerInvariant(name[0]) + name[1..]; if (element.TryGetProperty(camel, out value)) return true;
        value = default; return false;
    }

    private static bool TryDecimal(JsonElement element, out decimal value)
    {
        value = 0;
        try { return element.ValueKind == JsonValueKind.Number && element.TryGetDecimal(out value); }
        catch (FormatException) { return false; }
        catch (OverflowException) { return false; }
    }

    private static JsonDocument? TryDocument(string json)
    {
        try { return JsonDocument.Parse(json); }
        catch (JsonException) { return null; }
    }

    private async Task AddFailureAuditSafeAsync(RiskHistory history, RiskLimit? limit, Exception exception, CancellationToken cancellationToken)
    {
        try
        {
            repository.AddAudit(new AuditEvent(
                "risk.limits.evaluation_failed",
                nameof(RiskLimitEvaluationService),
                (limit?.Id ?? history.Id).ToString(),
                history.OrganizationId,
                history.InitiatingUserId,
                CorrelationId: history.CorrelationId,
                TraceId: history.TraceId,
                PayloadJson: MessageSerialization.Serialize(new Dictionary<string, object?>
                {
                    ["failureCode"] = "risk_limit_evaluation_failed",
                    ["exceptionType"] = exception.GetType().Name,
                    ["riskLimitId"] = limit?.Id,
                    ["metric"] = limit?.Metric,
                })));
            await repository.SaveChangesAsync(CancellationToken.None); // failure evidence saved; cancellation not silently swallowed
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { /* shutdown; no output blocking */ }
        catch { /* explicit metric + prior `RiskLimitEvaluationFailed`, no raw provider error; never propagate to risk output */ }
    }
}
