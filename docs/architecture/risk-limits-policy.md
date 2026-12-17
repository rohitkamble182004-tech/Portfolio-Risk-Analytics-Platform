# Risk Limits Policy

## 1. Purpose
This policy defines how risk limits are created, managed, evaluated, and enforced across organizations and portfolios. It ensures that limit evaluation is deterministic, idempotent, and safe — per-limit failures never block risk calculation output, and duplicate breach detection prevents duplicate alerts.

## 2. Scope
- Applies to all `RiskLimit` CRUD operations and `RiskLimitEvaluationService.EvaluateAsync`.
- Affects `PortfolioRisk.Api.Controllers.RiskManagementController` limit endpoints and `RiskLimitService`.
- Does not affect FastAPI routes, Python gRPC formulas, or Redis cache keys.

## 3. Entity: `risk_limits` Table (Additive Schema)
- **Additive only**: new table `risk_limits`, no existing tables modified.
- **Organization-scoped limits**: `PortfolioId` is nullable; `OrganizationId` is always set. Org-level limits apply to all portfolios within the organization (PortfolioId IS NULL).
- **Portfolio-scoped limits**: `PortfolioId` is set; limits apply only to that specific portfolio.

### 3.1. Key Constraints
- `PK_risk_limits` on `id`
- **Unique constraint**: `(organization_id, COALESCE(portfolio_id, '-'), name)` — ensures a limit name is unique within an organization, either at the organization level (portfolio_id is null) or at the portfolio level (portfolio_id is set). This is enforced at the application layer via `(org, portfolio_id_or_marker, name)` checks.
- `FK_risk_limits_organizations_OrganizationId` — always required
- `FK_risk_limits_portfolios_PortfolioId` — nullable; org-level limits have null PortfolioId
- `risk_limits.xmin` — internal version column

### 3.2. Limit Types Supported
| Limit Type | Metric Example | Comparison Operator | Default Severity |
|---|---|---|---|
| `var` | Value-at-Risk (VaR) | `GreaterThan` / `LessThan` | `warning` |
| `cvar` | Conditional Value-at-Risk (CVaR) | `GreaterThan` / `LessThan` | `warning` |
| `volatility` | Annualized volatility | `GreaterThan` / `LessThan` | `warning` |
| `concentration` | Portfolio concentration % | `GreaterThan` / `LessThan` | `warning` |
| `drawdown` | Maximum drawdown % | `GreaterThan` / `LessThan` | `warning` |
| `exposure` | Dollar exposure | `GreaterThan` / `LessThan` | `warning` |
| `custom` | Arbitrary metric path | `GreaterThan` / `LessThan` | `warning` |

### 3.3. Effective Date Range
- `effective_from_utc` — limit is active from this timestamp (inclusive, UTC)
- `effective_to_utc` — limit is active until this timestamp (exclusive, UTC); null means perpetual
- `AppliesTo(orgId, portfolioId, evaluatedAt)` domain method checks:
  1. `limit.Enabled == true`
  2. `evaluatedAt >= limit.EffectiveFromUtc`
  3. `limit.EffectiveToUtc == null || evaluatedAt <= limit.EffectiveToUtc`
  4. Portfolio match: `limit.PortfolioId == null || limit.PortfolioId == portfolioId`

### 3.4. Metric Extraction
- Each limit has a `metric` field (varchar, up to 128 chars) that specifies the JSON path or logical name of the value to evaluate.
- If `metric` is null or empty, `RiskLimitMetrics.DefaultFor(limit.LimitType)` provides the default metric name for the limit type (e.g., `varDollar` for `var`, `cvarDollar` for `cvar`, `annualizedVolatility` for `volatility`, etc.).
- Metric is read from the `RiskCalculation.ResultSnapshotJson` via `TryReadMetric()` in `RiskLimitEvaluationService.TryReadMetric()`:
  - Direct JSON path lookup (e.g., `varDollar`, `cvarDollar`, `varPct`, `cvarPct`, `annualizedVolatility`, `maxDrawdown`, `concentration`, `exposure`)
  - Defensive `$.` prefix paths
  - `TryReadCustomMetric()` as fallback for arbitrary paths
  - **Never invents numeric values** — if metric not found, `TryReadMetric` returns false and the limit is logged as `metric_unavailable` with no breach

### 3.5. Comparison Logic
- `ComparisonOperator` can be `GreaterThan`, `LessThan`, `GreaterThanOrEqual`, `LessThanOrEqual`, `Equal`, or `NotEqual`
- `RiskLimit.IsBreached(actualValue)` evaluates: `(operator == GreaterThan && actualValue > threshold) || (operator == LessThan && actualValue < threshold) || (operator == GreaterThanOrEqual && actualValue >= threshold) || (operator == LessThanOrEqual && actualValue <= threshold) || (operator == Equal && actualValue == threshold) || (operator == NotEqual && actualValue != threshold)`

## 4. CRUD Operations

### 4.1. Create (`POST /portfolios/{portfolioId}/risk-limits`)
- **Auth**: `RiskLimitsManage` permission
- **Requires**: `RequirePermissionAsync(PermissionConstants.RiskLimitsManage)` + `VerifyPortfolioOwnershipAsync(portfolioId, organizationId)`
- **Normalization**: `RiskLimit.NormalizeScope(scope)`, `RiskLimit.NormalizeType(limitType)`, `RiskLimit.NormalizeSeverity(severity)`; metric length <= 128 chars throws `RiskValidationException` if longer
- **Domain**: `RiskLimit.Create(organizationId, scopedPortfolioId, scope, name, limitType, metric, threshold, comparisonOperator, severity, enabled, effectiveFromUtc, effectiveToUtc, description, actorUserId, createdAtUtc)`
- **Audit**: `risk.limit.created` event with payload `{limitType, severity, scope}`
- **ProblemDetails**: safe mapping via `RiskProblemMapping.Map()` on validation/domain failures

### 4.2. Update (`PUT /portfolios/{portfolioId}/risk-limits/{riskLimitId}`)
- **Auth**: `RiskLimitsManage` permission
- **Requires**: read existing limit + permission + ownership checks
- **Updates**: all fields via `RiskLimit.Update()` domain method (name, limitType, metric, threshold, comparisonOperator, severity, enabled, effectiveFromUtc, effectiveToUtc, description, updatedAtUtc, normalized scope/type/severity)
- **Audit**: `risk.limit.updated` event with payload `{enabled}`
- **ProblemDetails**: safe mapping on validation failures

### 4.3. Delete (`DELETE /portfolios/{portfolioId}/risk-limits/{riskLimitId}`)
- **Auth**: `RiskLimitsManage` permission
- **Requires**: read existing limit + permission + ownership checks; `portfolioId == Guid.Empty` throws `RiskNotFoundException`
- **Action**: `repository.Remove(limit)` + `repository.AddAudit(new AuditEvent("risk.limit.deleted", ...))` with empty payload `{}`
- **Audit**: `risk.limit.deleted` event
- **ProblemDetails**: safe error mapping

### 4.4. List (`GET /portfolios/{portfolioId}/risk-limits`)
- **Auth**: `RiskLimitsRead` permission
- **Filters** (all optional):
  - `enabled` — boolean; filters by `limit.Enabled`
  - `scope` — `"portfolio"` or `"organization"`; normalized via `RiskLimit.NormalizeScope()`
  - `limitType` — e.g., `var`, `cvar`, `volatility`; normalized via `RiskLimit.NormalizeType()`
  - `metric` — free-form extraction path; trimmed; max 128 chars
  - `severity` — `info`, `warning`, `critical`; normalized via `RiskLimit.NormalizeSeverity()`
- **Pagination**: `page >= 1`, `pageSize 1-200`; safe bounds enforced
- **Sort**: always by `l.Name` ascending (per `EfCoreRiskLimitRepository.SearchAsync`)
- **ProblemDetails**: safe; no raw provider errors exposed

### 4.5. Find (`GET /portfolios/{portfolioId}/risk-limits/{riskLimitId}`)
- **Auth**: `RiskLimitsRead` permission
- Reads single limit by ID with tenant + portfolio ownership enforcement
- Safe `ProblemDetails` on not-found or cross-tenant denial

## 5. Evaluation Service (`RiskLimitEvaluationService.EvaluateAsync`)

### 5.1. Pipeline Overview
1. Read all applicable limits for the history's organization + portfolio at evaluation `atUtc` via `repository.ListForEvaluationAsync(orgId, portfolioId, atUtc)`
2. Filter by `limit.AppliesTo(orgId, portfolioId, evaluatedAt)` — effective date + enabled state
3. For each limit:
   a. **Metric extraction**: `TryReadMetric(history, calculation, limit.Metric, out actualValue)`
      - If metric not found → log `risk.limit.evaluation` with `reason: "metric_unavailable"`, `failureCode: null`; `continue` to next limit (no breach, no invented value)
      - If metric found → proceed
   b. **Breach check**: `limit.IsBreached(actualValue)`
      - If not breached → log `risk.limit.evaluation` with `result: "clear"`, `severity: limit.Severity`; `continue`
      - If breached → proceed to duplicate check
   c. **Duplicate check**: `repository.BreachExistsAsync(limit.OrganizationId, keyPreview)` where `keyPreview = $"risk.limit.breached:{history.OrganizationId:D}:{history.PortfolioId!.Value:D}:{history.SourceRiskCalculationId:D}:{limit.Id:D}:{metric}"`
      - If duplicate → log `risk.limit.evaluation` with `result: "duplicate"`, `severity: limit.Severity`; `continue` (no new breach record)
      - If new breach → proceed
   d. **Create breach**: `RiskLimitBreach.Create(limit, history, metric, actualValue, safeMessage, evaluatedAt)`
      - Persists to repository
      - Adds audit event `risk.limit.breached` with payload:
        ```json
        {"riskLimitId": breach.RiskLimitId, "breachId": breach.Id, "limitType": breach.LimitType, "metric": breach.Metric, "severity": breach.Severity, "failureCode": breach.FailureCode}
        ```
      - Adds outbox message `BreachOutbox(breach, traceContext, traceParent, traceState)` which serializes `RiskLimitBreachedEvent` and publishes to RabbitMQ `risk.limit-breached` routing key
      - Logs `risk.limit.evaluation` with `result: "breached"`, `severity: limit.Severity`, `metric`, `limitType`
   e. **Per-limit failure catch**: if any exception occurs during evaluation of a single limit, it is caught and:
      - Logs `risk.limit.evaluation` with `result: "failed"`, `failureCode: exception.GetType().Name`, `metric: limit.Metric`
      - Calls `AddFailureAuditSafeAsync(history, limit, exception, cancellationToken)` — saves failure evidence to DB; does NOT block risk output
      - Evaluation of remaining limits continues unaffected

### 5.2. Outer Exception Handling
- If the entire evaluation loop throws, outer catch logs `failed` with `failureCode: exception.GetType().Name`
- Calls `AddFailureAuditSafeAsync(history, null, exception, cancellationToken)` — failure evidence saved; cancellation not silently swallowed
- **Shielding**: `RiskApplicationService` (caller) protects risk output; per-limit failures never propagate to the caller's return value

### 5.3. Monitoring Emissions (safe tags only)
| Metric | Tags (safe only) |
|---|---|
| `RiskLimitEvaluation(operation, result, severity, metric, limitType, failureCode, reason)` | `operation`, `result`, `message_type` ("RiskLimitBreachedEvent"), `key_type` ("risk_limit"), `failure_code`, `reason` |
| `RiskLimitBreach(limitType, metric, severity, scope, calculationType, result)` | `evaluate`, `result`, `message_type` ("RiskLimitBreachedEvent"), `key_type` ("risk_limit"), `failure_code` "risk_limit_breached" — **`limitType`, `metric`, `severity`, `scope` are intentionally NOT emitted as tags** per safe-tag policy |
| `RiskLimitFailures` increment when `result == "failed"` | `operation`, `result`, `message_type` ("RiskLimitBreachedEvent"), `key_type` ("risk_limit"), `failure_code` (e.g., `risk_limit_evaluation_failed`), `reason` |

## 6. Breach Event & Outbox

### 6.1. `RiskLimitBreach.Create()`
- Creates a `RiskLimitBreach` entity with all required fields:
  - `OrganizationId`, `PortfolioId`, `RiskLimitId`, `RiskHistoryId`, `SourceRiskCalculationId`, `RequestId`, `InitiatingUserId`
  - `LimitName`, `LimitType`, `Metric`, `ActualValue`, `Threshold`, `ComparisonOperator`, `Severity`, `Scope`
  - `CalculationType`, `Method` (from history)
  - `SafeMessage` — redaction via `MessageSerializationSafe()` (omits password/secret/token/jwt/authorization/connectionstring/api_key)
  - `FailureCode` = `"risk_limit_breached"` (default; changed to specific code on duplicate/metric_unavailable/failed)
  - `CorrelationId`, `TraceId`, `TraceContext`, `TraceParent`, `TraceState` — from history/calculation context
  - `IdempotencyKey` = `"risk.limit.breached:{orgD}:{portD}:{calcIdD}:{limitD}:{metric}"`
  - `OccurredAtUtc`, `CreatedAtUtc` = evaluation time

### 6.2. Outbox Message (`BreachOutbox()`)
- Creates `OutboxMessage` with:
  - `organizationId`, `portfolioId` from breach
  - `aggregateId` = breach.Id
  - `requestId` = breach.RequestId
  - `correlationId` = breach.CorrelationId
  - `traceId` = breach.TraceId
  - `traceParent` / `traceState` from parameters or breach
  - `messageType` = `nameof(RiskLimitBreachedEvent)`
  - `routingKey` = `RabbitMqContracts.RoutingRiskLimitBreached` = `"risk.limit-breached"`
  - `schemaVersion` = `MessageSchema.Version` (= 1)
  - `payloadJson` = `MessageSerialization.Serialize(riskLimitBreachedEvent)`
  - `payloadHash` = `MessageSerialization.Sha256(payloadJson)`
  - `idempotencyKey` = breach.IdempotencyKey
  - `createdAtUtc` = evaluatedAtSafe(breach.OccurredAtUtc)
  - `traceContext` = traceContext or breach.TraceContext
- Stored via `EfCoreOutboxStore.Add()`; claimed asynchronously via `ClaimPendingAsync` with `FOR UPDATE SKIP LOCKED`; marked `published` via `MarkPublishedAsync` or `MarkFailedAsync`; dead-lettered via status `dead_lettered`

### 6.3. RiskLimitBreachedEvent Contract
See `docs/architecture/phase4e-risk-history-limits-monitoring-decisions.md` for full field definitions; key points:
- Safe fields only: `riskLimitId`, `breachId`, `limitType`, `metric`, `severity`, `failureCode`, `safeMessage`
- Sensitive data redaction: `SafeMessage` omits password/secret/token/jwt/authorization/connectionstring/api_key via `RiskLimitBreach.MessageSerializationSafe()`
- `FailureCode` default = `"risk_limit_breached"`; changed to `"validation_error"`, `"not_found"`, `"forbidden"`, `"poison_message"`, `"unsupported_schema_version"`, `"invalid_message"`, or `"risk_limit_evaluation_failed"` depending on context
- `SchemaVersion` = 1; `MessageType` = `nameof(RiskLimitBreachedEvent)`
- No JWTs, no connection strings, no payload secrets in the event

### 6.4. Consumer (`RiskLimitEvaluationConsumer`)
- Consumes from `RabbitMqContracts.RiskLimitQueue` = `"portfolio-risk.risk-limits"`
- **Idempotency**: `ConsumerIdempotencyKey(breachId, messageId)` = `"risk.limit.breached.observed:{breachId:D}:{messageId:D}"`; if `ConsumerKeyExistsAsync` → return early (duplicate-safe, at-least-once)
- **Schema validation**: `envelope.SchemaVersion == MessageSchema.Version`; `envelope.MessageType == nameof(RiskLimitBreachedEvent)`; `envelope.PayloadHash == MessageSerialization.Sha256(envelope.Payload)`; all throw `PoisonMessageException` → DLQ
- **Event validation**: `ValidateEvent(envelope, riskEvent)` checks all required ids match between envelope and event; `PoisonMessageException` → DLQ on mismatch
- **Tenant revalidation** (from trusted payload, NOT client-controlled):
  - Organization exists + `IsActive`
  - User exists + `IsActive`
  - User is active member of organization
  - User has `RiskLimitsRead` permission
  - Portfolio exists + `OrganizationId` matches event's `OrganizationId`
- **Breach revalidation**: persists `breach` from DB by `breach.Id == riskEvent.BreachId` + `OrganizationId` + `PortfolioId` + `RiskLimitId`; if missing → `PoisonMessageException` → DLQ
- **Lineage revalidation**: `breach.CorrelationId == riskEvent.CorrelationId` AND `breach.TraceId == riskEvent.TraceId` AND `breach.RequestId == riskEvent.RequestId` AND `breach.RiskHistoryId == riskEvent.RiskHistoryId` AND `breach.IdempotencyKey == riskEvent.IdempotencyKey`; if mismatch → `PoisonMessageException` → DLQ
- **History existence**: `RiskHistory` record must exist for the given `RiskHistoryId` + `OrganizationId` + `PortfolioId` + `SourceRiskCalculationId`; if not → `PoisonMessageException` → DLQ
- **Sensitive payload defense**: if `breach.SafeMessage` contains "secret" or "jwt" → `PoisonMessageException` → DLQ
- **Idempotency record**: adds `IdempotencyRecord` with consumer key, payload hash, status `"recorded"`, response snapshot `{"breachId": breach.Id, "result": "observed"}`
- **Audit**: adds `AuditEvent` `"risk.limit.breached.observed"` with `breachId`, `riskLimitId`, `failureCode`, `severity`, `result: "observed"`
- **Monitoring**: `RiskMonitoringMetrics.RiskLimitEvaluation(breach.CalculationType, "observed", breach.Severity, breach.Metric, breach.LimitType, breach.FailureCode)` with safe tags only

## 7. Health Check Tags (Safe Only)
- Allowed: `operation`, `result`, `reason`, `message_type`, `key_type`, `failure_code`
- Prohibited: tenant ID, portfolio ID, user ID, cache key, payload, JWT, secret, connection string

## 8. Known Limitations
1. **Metric absence → no breach** — if a limit's metric cannot be read from the calculation result, no breach is invented; the limit is logged as `metric_unavailable` and evaluation continues. This is by design to prevent numeric invention.
2. **Per-limit failures do not block risk output** — a single limit evaluation exception is caught; remaining limits are still evaluated; the caller's risk result is unaffected.
3. **Duplicate suppression is idempotency-key scoped** — two different messages with the same `IdempotencyKey` result in the second being a no-op. If the same breach is evaluated from different calculation runs with different keys, both breaches are recorded (constrained by the `(org, portfolio, name)` uniqueness rule).
4. **`SafeMessage` redaction is best-effort** — the `MessageSerializationSafe()` method checks for known sensitive markers; custom secrets not in the list may pass through. Defense in depth: consumer rejects messages where `SafeMessage` contains "secret" or "jwt".
5. **Effective date range is inclusive/exclusive** — `effective_from_utc` is inclusive, `effective_to_utc` is exclusive; boundary conditions at midnight UTC should be tested carefully.

## 9. Compliance
- No FastAPI routes are modified.
- No Python formulas are changed.
- No Redis keys are affected.
- All existing Phase 4A-4D behavior is preserved.
- Original database migrations are intact.
- Per-limit failures never propagate to risk calculation output.
- Duplicate breach detection prevents alert flooding.
- All metric tags are safe (no tenant/portfolio/user IDs, no payload, no JWT, no connection string).
## Phase 4F Status
**Explicit confirmation: Phase 4F has not started.** This Phase 4E risk-limits policy is strictly additive; no external notifications (email/Slack), Kafka, market redesign, AI recommendations, FastAPI removal, Python formula changes, frontend cutover, or changes to existing tables/migrations. `RiskLimitBreachedEvent` is prepared for future notification consumers only. All Phase 4A-4D behavior is preserved; FastAPI remains operational.
