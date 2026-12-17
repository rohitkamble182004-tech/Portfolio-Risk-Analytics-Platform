# Monitoring and Observability Policy

## 1. Purpose
This policy defines the metrics, health checks, and observability patterns for the Portfolio Risk Dashboard Phase 4E extension. It ensures all monitoring data uses safe tags only (never exposing tenant IDs, portfolio IDs, user IDs, cache keys, payloads, JWTs, secrets, or connection strings) and that health checks provide readiness information without leaking sensitive values.

## 2. Metrics: `RiskMonitoringMetrics` Meter (`PortfolioRisk.RiskMonitoring`)
All counters, histograms, and gauges in the `RiskMonitoringMetrics` class emit metrics with **safe tags only**. The `Safe()` helper method ensures no raw sensitive values appear in tag values.

### 2.1. Allowed Tag Keys (safe)
| Tag Key | Description | Example Value |
|---|---|---|
| `operation` | Name of the operation being measured | `"record"`, `"evaluate"`, `"clear"`, `"breached"`, `"observed"`, `"publish"`, `"consume"` |
| `result` | Outcome of the operation | `"completed"`, `"clear"`, `"breached"`, `"failed"`, `"observed"`, `"recorded"` |
| `reason` | Optional free-form reason (never contains sensitive values) | `"metric_unavailable"`, `"duplicate"`, `"from must be earlier than to"`, `""` (empty) |
| `message_type` | AMQP/message type identifier | `"RiskLimitBreachedEvent"`, `"risk.calculation-completed"`, `"simulation.completed"` |
| `key_type` | Category of key being tracked | `"risk"`, `"risk_limit"`, `"risk_history"`, `"outbox"`, `"rabbitmq"`, `"worker"`, `"simulation"` |
| `failure_code` | Specific failure code if result is `failed` | `"validation_error"`, `"not_found"`, `"forbidden"`, `"poison_message"`, `"unsupported_schema_version"`, `"invalid_message"`, `"risk_limit_evaluation_failed"`, `"risk_limit_breached"` |

### 2.2. Prohibited Tag Keys (never emitted)
The following must NEVER appear as metric tag values:
- Any tenant ID or organization ID
- Any portfolio ID
- Any user ID
- Any cache key
- Any raw payload or JSON string
- Any JWT token or part thereof
- Any secret or connection string
- Any correlation ID or trace ID
- Any numeric UUID or guidance value

### 2.3. `Safe()` Helper
The `RiskMonitoringMetrics.Safe(string? value)` method implements the redaction logic:
1. Returns `"none"` if `value` is null or whitespace
2. Trims the value; if it contains any sensitive marker substring (case-insensitive), returns `"redacted"`:
   - `password`, `passwd`, `secret`, `token`, `jwt`, `authorization`, `connectionstring`, `connection_string`, `connection string`, `connection-string`, `apikey`, `api_key`
3. truncates to 64 characters max (`trimmed.Length <= 64 ? trimmed : trimmed[..64]`)
4. Never emits raw payload values, IDs, keys, or secrets

### 2.4. Metric Catalog
| Metric Name | Type | Tags (safe only) | Description |
|---|---|---|---|
| `portfolio_risk_risk_calculations_total` | Counter | `operation`, `result`, `message_type`, `key_type`, `failure_code` | Total risk calculations processed |
| `portfolio_risk_risk_calculation_duration_ms` | Histogram | same safe tags | Duration of risk calculation in ms |
| `portfolio_risk_simulation_runs_total` | Counter | `operation`, `result`, `message_type`, `key_type`, `failure_code` | Total simulation runs |
| `portfolio_risk_simulation_duration_ms` | Histogram | same safe tags | Duration of simulation run in ms |
| `portfolio_risk_risk_limit_evaluations_total` | Counter | `operation`, `result`, `reason`, `message_type` ("RiskLimitBreachedEvent"), `key_type` ("risk_limit"), `failure_code`, `reason` | Total limit evaluations |
| `portfolio_risk_risk_limit_breaches_total` | Counter | `evaluate`, `result`, `message_type` ("RiskLimitBreachedEvent"), `key_type` ("risk_limit"), `failure_code` "risk_limit_breached" | Total breach events recorded |
| `portfolio_risk_risk_limit_failures_total` | Counter | `operation`, `result`, `message_type` ("RiskLimitBreachedEvent"), `key_type` ("risk_limit"), `failure_code`, `reason` | Total limit evaluation failures |
| `portfolio_risk_risk_history_records_total` | Counter | `record`, `recorded`, `calculationType`, `key_type` ("risk_history"), `failure_code` (empty) | Total risk history records |
| `portfolio_risk_outbox_pending` | Gauge (observable) | `key_type` ("outbox") | Current outbox pending count |
| `portfolio_risk_outbox_retry_total` | Counter | `operation`, `result`, `message_type`, `key_type`, `failure_code` | Total outbox retry attempts |
| `portfolio_risk_outbox_dead_letter_total` | Counter | `operation`, `result`, `message_type`, `key_type`, `failure_code` | Total outbox dead-lettered messages |
| `portfolio_risk_outbox_published_total` | Counter | `operation`, `result`, `message_type`, `key_type` | Total outbox messages published |
| `portfolio_risk_rabbitmq_failures_total` | Counter | `operation`, `message_type`, `key_type`, `failure_code` | Total RabbitMQ publish/consume failures |
| `portfolio_risk_rabbitmq_retries_total` | Counter | `operation`, `message_type`, `key_type`, `failure_code` | Total RabbitMQ retry attempts |
| `portfolio_risk_rabbitmq_queue_depth` | Gauge (observable) | `key_type` ("rabbitmq") | Current RabbitMQ queue depth |
| `portfolio_risk_worker_processed_total` | Counter | `operation`, `result`, `message_type`, `key_type`, `failure_code` | Total worker messages processed |
| `portfolio_risk_worker_failed_total` | Counter | `operation`, `result`, `message_type`, `key_type`, `failure_code` | Total worker message processing failures |
| `portfolio_risk_worker_processing_duration_ms` | Histogram | `operation`, `result`, `message_type`, `key_type`, `failure_code` | Worker message processing duration in ms |
| `portfolio_risk_worker_active` | Gauge (observable) | `key_type` ("worker") | Worker active flag (true/false) |

### 2.5. Metric Emission Methods
Each method in `RiskMonitoringMetrics` calls `Tags()` with safe values and then records/ adds the counter/histogram/ gauge.

```csharp
// Example: RiskCalculation
public void RiskCalculation(string operation, string result, string messageType, string failureCode, double durationMs)
{
    RiskCalculations.Add(1, Tags(operation, result, messageType, "risk", failureCode));
    RiskCalculationDuration.Record(Math.Max(0, durationMs), Tags(operation, result, messageType, "risk", failureCode));
}

// Example: RiskLimitEvaluation
public void RiskLimitEvaluation(string operation, string result, string? severity = null, string? metric = null, string? limitType = null, string? failureCode = null, string? reason = null)
{
    RiskLimitEvaluations.Add(1, Tags(operation, result, "RiskLimitBreachedEvent", "risk_limit", failureCode ?? string.Empty, reason ?? severity ?? metric ?? limitType ?? string.Empty));
    if (result == "failed") RiskLimitFailures.Add(1, Tags(operation, result, "RiskLimitBreachedEvent", "risk_limit", failureCode ?? "risk_limit_evaluation_failed", reason ?? string.Empty));
}

// Example: RiskLimitBreach (note: limitType, metric, severity, scope intentionally NOT as tags)
public void RiskLimitBreach(string limitType, string metric, string severity, string scope, string calculationType, string result)
{
    RiskLimitBreaches.Add(1, Tags("evaluate", result, "RiskLimitBreachedEvent", "risk_limit", "risk_limit_breached"));
    // `limitType`, `metric`, `severity`, `scope` intentionally not emitted as tags.
}

// Example: Worker
public void Worker(string operation, string result, string messageType, string failureCode, double durationMs, bool retried = false, bool failed = false)
{
    WorkerProcessed.Add(1, Tags(operation, result, messageType, "worker", failureCode));
    WorkerDuration.Record(Math.Max(0, durationMs), Tags(operation, result, messageType, "worker", failureCode));
    if (retried) WorkerRetried.Add(1, Tags(operation, result, messageType, "worker", failureCode));
    if (failed) WorkerFailed.Add(1, Tags(operation, result, messageType, "worker", failureCode));
}
```

## 3. Health Checks

### 3.1. Health Check Registry (`HealthCheckExtensions.AddPortfolioRiskHealthChecks`)
All health checks are registered via `IServiceCollection.AddPortfolioRiskHealthChecks(configuration)`. The `/health/ready` endpoint remains a Phase 2 Python-engine readiness check; `/health/ready-phase4e` adds Phase 4E infrastructure checks.

### 3.2. Health Check Table

| Check | Name | Tags | Dependencies | Output Sanitization |
|---|---|---|---|---|
| Liveness | `/health/live` | `ops` | Process only; `Predicate = _ => false`; no external deps | `status: "healthy"`, `totalDurationMs` only |
| Readiness (Python engine) | `/health/ready` | `python_risk_engine` (Phase 2 contract) | Predicate contains `RiskEngineHealthCheck.ReadyTag` | Safe output; no raw provider errors |
| Readiness (Phase 4E) | `/health/ready-phase4e` | `phase4e` | Predicate contains `Phase4eReadyTag` | Includes PostgreSQL, Redis, RabbitMQ, Worker, Outbox, RiskEngine; safe data only |
| Readiness (full) | `/health/ready-full` | `ops` | Predicate = `_ => true` | All checks; safe output |
| PostgreSQL | `/health/postgresql` | `ops` | `PostgreSqlHealthCheck.Name` | `status: "healthy"/"unhealthy"`, `description` (no raw connection string) |
| Redis Cache | `/health/redis` | `ops` | `RedisCacheHealthCheck.Name` | `status`, `description` — reachability only; no key output |
| RabbitMQ | `/health/rabbitmq` | `ops` | `RabbitMqHealthCheck.Name` | `status`, `simulationConsumers`, `riskLimitConsumers`, `simulationQueueDepth`, `riskLimitQueueDepth`, `commandsDlqDepth`, `eventsDlqDepth` — all from durable topology queries, no payload, no keys |
| Risk Engine | `/health/risk-engine` | `phase4e,python_risk_engine` | `RiskEngineHealthCheck.Name` (conditional via `FEATURE__ENABLE_GRPC_ENGINE_HEALTH`) | gRPC channel health; no JWT forwarding |
| Worker | `/health/worker` | `ops` | `WorkerHealthCheck.Name` | Liveness of hosted `BackgroundService`; no HTTP controller dependency |
| Outbox | `/health/outbox` | `ops` | `OutboxPublisherHealthCheck.Name` | `IsHealthy`, `LastSuccessfulPollAtUtc`; safe queue depth only |
| PostgreSQL (granular) | `/health/db` | `ops` | `PostgreSqlHealthCheck.Name` | Individual exposure; safe output |
| Redis (granular) | `/health/cache` | `ops` | `RedisCacheHealthCheck.Name` | Individual exposure; reachability only |
| RabbitMQ (granular) | `/health/rabbit` / `/health/mq` | `ops` | `RabbitMqHealthCheck.Name` | Individual exposure; durable topology depth |
| Risk Engine (granular) | `/health/risk-engine` / `/health/python` / `/health/python-grpc` / `/health/grpc` | `ops` | `RiskEngineHealthCheck.Name` | Individual exposure; no JWT |
| Worker (granular) | `/health/worker` | `ops` | `WorkerHealthCheck.Name` | Individual exposure |

### 3.3. `/health/ready-phase4e` Details
- **Predicate**: `check => check.Tags.Contains(Phase4eReadyTag)` where `Phase4eReadyTag = "phase4e"`
- **Includes checks**: PostgreSQL, Redis, RabbitMQ, Worker, Outbox Publisher, Risk Engine (if `FEATURE__ENABLE_GRPC_ENGINE_HEALTH` is true, which defaults to `true`)
- **Response**: `status: "healthy"` or `"unhealthy"`; `totalDurationMs`; per-check entries with `name`, `status`, `description`, `durationMs`, and `data` filtered to `string | bool | int | long | double` only — no raw exception messages, no connection strings, no payload exposure
- **Safe tags on `/health/ready-phase4e`**: `operation`, `result`, `reason`, `message_type`, `key_type`, `failure_code` only — never tenant/portfolio/user IDs, no cache keys, no payload, no JWT, no connection string

### 3.4. `/health/ready` (Unchanged Phase 2 Contract)
- **Predicate**: `check => check.Tags.Contains(RiskEngineHealthCheck.ReadyTag)` where `RiskEngineHealthCheck.ReadyTag = "python_risk_engine"`
- **Includes**: Only the Python gRPC risk engine health check
- **Does NOT include**: PostgreSQL, Redis, RabbitMQ, Worker, Outbox — these are on `/health/ready-phase4e`
- **Purpose**: Maintains backward compatibility with Phase 2 / existing FastAPI integration contract

### 3.5. Health Check Output Sanitization (`WriteHealthResponse`)
The `HealthCheckExtensions.WriteHealthResponse()` method serializes the health report with these safeguards:
```csharp
var payload = new
{
    status = report.Status.ToString(),
    totalDurationMs = report.TotalDuration.TotalMilliseconds,
    checks = report.Entries.Select(entry => new
    {
        name = entry.Key,
        status = entry.Value.Status.ToString(),
        description = entry.Value.Description,
        durationMs = entry.Value.Duration.TotalMilliseconds,
        data = entry.Value.Data.Where(kvp => kvp.Value is string or bool or int or long or double).ToDictionary(kvp => kvp.Key, kvp => kvp.Value),
        // exception details intentionally omitted
    }),
};
```
- Only `string`, `bool`, `int`, `long`, `double` values are included in the `data` dictionary — all other types (including exception objects, connection strings, raw JSON) are filtered out
- `description` is free-text but sanitized at source (no raw provider errors leaked from health check implementations)
- The `data` dictionary is the primary vector for accidental secret leakage; the filter ensures only safe primitive types pass through

## 4. Tag Policy Enforcement

### 4.1. Automated Checks (CI/gate)
- Any metric tag value that contains a prohibited substring (tenant ID, portfolio ID, user ID, etc.) must fail the build or test suite.
- The `Safe()` helper is the single point of tag value sanitization; all metric emitters must go through it.

### 4.2. Manual Review
- Code review must verify that no metric emission direct-embeds a UUID, connection string, or JWT claim.
- The `Safe()` helper must be called for any string that could contain sensitive data before it's used as a metric tag.

### 4.3. Prohibited tag examples (will cause rework):
- `Tags("risk_calc", "completed", "my-portfolio-123", "risk_limit")` — portfolio ID in tag → **FAIL**
- `Tags("eval", "failed", "secret-key-xyz", "risk_limit", "validation_error")` — secret in tag → **FAIL**
- `Tags("publish", "healthy", "user-jwt-abc", "outbox")` — JWT in tag → **FAIL**
- `Tags("consume", "completed", "cache::user::123", "worker")` — cache key in tag → **FAIL**

Allowed examples:
- `Tags("eval", "completed", "RiskLimitBreachedEvent", "risk_limit")` → **PASS**
- `Tags("eval", "failed", "validation_error", "risk_limit", "risk_limit_evaluation_failed")` → **PASS**
- `Tags("record", "recorded", "VaR", "risk_history")` → **PASS**
- `Tags("publish", "healthy", "none", "outbox")` → **PASS** (using `"none"` for empty/redacted)

## 5. Known Limitations
1. **`Safe()` substring matching is not perfect** — a legitimate value containing a sensitive substring (e.g., "connection" in a portfolio name like "Connection Corp") will be redacted to `"redacted"`. This is by design; no raw secrets in metric tags.
2. **Gauge observables are process-local** — `RiskMonitoringMetrics.SetOutboxPending(long)` uses `Interlocked.Exchange`; in a multi-instance setup, the displayed value is only the local instance's count, not the aggregate.
3. **RabbitMQ health check requires broker** — if RabbitMQ is down, `RabbitMqHealthCheck.CheckHealthAsync` returns `Unhealthy("RabbitMQ is unavailable.")` with no raw connection output; the check gracefully falls back.
4. **`/health/ready` only checks Python engine** — Phase 4E infrastructure is on `/health/ready-phase4e`; teams unfamiliar with the new endpoint may think the system is unhealthy when only the Python gRPC check is pending.
5. **Worker health check is liveness only** — the `WorkerHealthCheck` checks if the hosted `BackgroundService` is running; it does not verify database connectivity or message processing correctness.

## 6. Compliance
- No metric tag contains tenant ID, portfolio ID, user ID, cache key, payload, JWT, secret, or connection string.
- All health check descriptions are sanitized; no raw provider errors or connection strings in output.
- `/health/ready` unchanged (Phase 2 Python-engine contract); `/health/ready-phase4e` adds Phase 4E infrastructure.
- `/health/live` process-only liveness; no external dependencies.
- `WriteHealthResponse` filters data dictionary to safe primitive types only.
- Monitoring policies reviewed as part of every Phase 4E merge.
- No FastAPI routes are modified; no Python formulas changed; no Redis keys affected.
## Phase 4F Status
**Explicit confirmation: Phase 4F has not started.** This Phase 4E monitoring policy adds metrics + health checks only; no Kafka, external alerting/notification delivery, market redesign, FastAPI removal, Python changes, frontend cutover, or changes to existing Redis keys / FastAPI cache / PostgreSQL tables / migrations. Safe-tag policy holds. All Phase 4A-4D behavior is preserved.
