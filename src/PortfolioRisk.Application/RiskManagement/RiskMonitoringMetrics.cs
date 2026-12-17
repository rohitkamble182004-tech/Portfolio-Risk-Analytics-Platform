using System.Diagnostics.Metrics;

namespace PortfolioRisk.Application.RiskManagement;

public sealed class RiskMonitoringMetrics
{
    public const string MeterName = "PortfolioRisk.RiskMonitoring";
    public const string RiskCalculationsMetric = "portfolio_risk_risk_calculations_total";
    public const string RiskCalculationDurationMetric = "portfolio_risk_risk_calculation_duration_ms";
    public const string SimulationRunsMetric = "portfolio_risk_simulation_runs_total";
    public const string SimulationDurationMetric = "portfolio_risk_simulation_duration_ms";
    public const string RiskLimitEvaluationsMetric = "portfolio_risk_risk_limit_evaluations_total";
    public const string RiskLimitBreachesMetric = "portfolio_risk_risk_limit_breaches_total";
    public const string RiskLimitFailuresMetric = "portfolio_risk_risk_limit_failures_total";
    public const string RiskHistoryRecordsMetric = "portfolio_risk_risk_history_records_total";
    public const string OutboxPendingMetric = "portfolio_risk_outbox_pending";
    public const string OutboxPublishLagMetric = "portfolio_risk_outbox_publish_lag_ms"; // Phase4H additive; safe tags only; no per-tenant labels
    public const string OutboxRetryMetric = "portfolio_risk_outbox_retry_total";
    public const string OutboxDeadLetterMetric = "portfolio_risk_outbox_dead_letter_total";
    public const string OutboxPublishedMetric = "portfolio_risk_outbox_published_total";
    public const string RabbitMqFailuresMetric = "portfolio_risk_rabbitmq_failures_total";
    public const string RabbitMqRetriesMetric = "portfolio_risk_rabbitmq_retries_total";
    public const string RabbitMqQueueDepthMetric = "portfolio_risk_rabbitmq_queue_depth";
    public const string RabbitMqQueueDepthsMetric = "portfolio_risk_rabbitmq_queue_depths"; // Phase4H additive breakdown; safe `key_type` only; no queue payload
    public const string WorkerProcessedMetric = "portfolio_risk_worker_processed_total";
    public const string WorkerFailedMetric = "portfolio_risk_worker_failed_total";
    public const string WorkerRetriedMetric = "portfolio_risk_worker_retried_total";
    public const string WorkerDurationMetric = "portfolio_risk_worker_processing_duration_ms";
    public const string WorkerActiveMetric = "portfolio_risk_worker_active";

    private static readonly Meter Meter = new(MeterName);
    private static readonly Counter<long> RiskCalculations = Meter.CreateCounter<long>(RiskCalculationsMetric);
    private static readonly Histogram<double> RiskCalculationDuration = Meter.CreateHistogram<double>(RiskCalculationDurationMetric);
    private static readonly Counter<long> SimulationRuns = Meter.CreateCounter<long>(SimulationRunsMetric);
    private static readonly Histogram<double> SimulationDuration = Meter.CreateHistogram<double>(SimulationDurationMetric);
    private static readonly Counter<long> RiskLimitEvaluations = Meter.CreateCounter<long>(RiskLimitEvaluationsMetric);
    private static readonly Counter<long> RiskLimitBreaches = Meter.CreateCounter<long>(RiskLimitBreachesMetric);
    private static readonly Counter<long> RiskLimitFailures = Meter.CreateCounter<long>(RiskLimitFailuresMetric);
    private static readonly Counter<long> RiskHistoryRecords = Meter.CreateCounter<long>(RiskHistoryRecordsMetric);
    private static readonly Counter<long> WorkerProcessed = Meter.CreateCounter<long>(WorkerProcessedMetric);
    private static readonly Counter<long> WorkerFailed = Meter.CreateCounter<long>(WorkerFailedMetric);
    private static readonly Counter<long> WorkerRetried = Meter.CreateCounter<long>(WorkerRetriedMetric);
    private static readonly Histogram<double> WorkerDuration = Meter.CreateHistogram<double>(WorkerDurationMetric);
    private long _workerActive;
    private long _outboxPending;
    private long _outboxPublishLagMs;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, long> _rabbitMqQueueDepths = new();

    public static RiskMonitoringMetrics Shared { get; } = new();

    public RiskMonitoringMetrics()
    {
        Meter.CreateObservableGauge(WorkerActiveMetric, () => _workerActive);
        Meter.CreateObservableGauge(OutboxPendingMetric, () => _outboxPending);
        Meter.CreateObservableGauge(OutboxPublishLagMetric, () => _outboxPublishLagMs);
        Meter.CreateObservableGauge(RabbitMqQueueDepthsMetric, () => _rabbitMqQueueDepths.Select(kvp => new Measurement<long>(
            Math.Max(0, kvp.Value), new KeyValuePair<string, object?>("key_type", Safe(kvp.Key)))));
    }

    public void RiskCalculation(string operation, string result, string messageType, string failureCode, double durationMs)
    {
        RiskCalculations.Add(1, Tags(operation, result, messageType, "risk", failureCode));
        RiskCalculationDuration.Record(Math.Max(0, durationMs), Tags(operation, result, messageType, "risk", failureCode));
    }

    public void Simulation(string operation, string result, string messageType, string failureCode, double durationMs)
    {
        SimulationRuns.Add(1, Tags(operation, result, "simulation", "simulation", failureCode));
        SimulationDuration.Record(Math.Max(0, durationMs), Tags(operation, result, "simulation", "simulation", failureCode));
    }

    public void RiskHistoryRecorded(string calculationType, string method)
    {
        RiskHistoryRecords.Add(1, Tags("record", "recorded", calculationType, "risk_history", string.Empty));
    }

    public void RiskLimitEvaluation(string operation, string result, string? severity = null, string? metric = null, string? limitType = null, string? failureCode = null, string? reason = null)
    {
        RiskLimitEvaluations.Add(1, Tags(operation, result, "RiskLimitBreachedEvent", "risk_limit", failureCode ?? string.Empty, reason ?? severity ?? metric ?? limitType ?? string.Empty));
        if (result == "failed") RiskLimitFailures.Add(1, Tags(operation, result, "RiskLimitBreachedEvent", "risk_limit", failureCode ?? "risk_limit_evaluation_failed", reason ?? string.Empty));
    }

    public void RiskLimitBreach(string limitType, string metric, string severity, string scope, string calculationType, string result)
    {
        // `limitType`, `metric`, `severity`, `scope`, `calculationType` intentionally not emitted as tags.
        RiskLimitBreaches.Add(1, Tags("evaluate", result, "RiskLimitBreachedEvent", "risk_limit", "risk_limit_breached"));
    }

    public void Worker(string operation, string result, string messageType, string failureCode, double durationMs, bool retried = false, bool failed = false)
    {
        WorkerProcessed.Add(1, Tags(operation, result, messageType, "worker", failureCode));
        WorkerDuration.Record(Math.Max(0, durationMs), Tags(operation, result, messageType, "worker", failureCode));
        if (retried) WorkerRetried.Add(1, Tags(operation, result, messageType, "worker", failureCode));
        if (failed) WorkerFailed.Add(1, Tags(operation, result, messageType, "worker", failureCode));
    }

    public void SetWorkerActive(bool active) => Interlocked.Exchange(ref _workerActive, active ? 1 : 0);
    public void SetOutboxPending(long pending) => Interlocked.Exchange(ref _outboxPending, Math.Max(0, pending));
    public void SetOutboxPublishLagMs(double lagMs) => Interlocked.Exchange(ref _outboxPublishLagMs, Math.Max(0, (long)Math.Round(lagMs))); // aggregate gauge; no per-tenant tag
    public void SetRabbitMqQueueDepths(IReadOnlyDictionary<string, long> depths)
    {
        _rabbitMqQueueDepths.Clear();
        foreach (var kvp in depths) _rabbitMqQueueDepths[Safe(kvp.Key)] = Math.Max(0, kvp.Value); // safe `key_type`; no queue payload
    }
    public void SetQueueDepth(long pending) => SetOutboxPending(pending);

    private static System.Diagnostics.TagList Tags(string operation, string result, string messageType, string keyType, string failureCode, string reason = "") => new()
    {
        { "operation", Safe(operation) },
        { "result", Safe(result) },
        { "reason", Safe(reason) },
        { "message_type", Safe(messageType) },
        { "key_type", Safe(keyType) },
        { "failure_code", Safe(failureCode) },
    };

    private static string Safe(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "none";
        var trimmed = value.Trim();
        string[] sensitive = ["password", "passwd", "secret", "token", "jwt", "authorization", "connectionstring", "connection_string", "connection string", "connection-string", "apikey", "api_key"];
        if (sensitive.Any(marker => trimmed.Contains(marker, StringComparison.OrdinalIgnoreCase))) return "redacted";
        return trimmed.Length <= 64 ? trimmed : trimmed[..64]; // no raw payload, ids, keys, or secrets
    }
}
