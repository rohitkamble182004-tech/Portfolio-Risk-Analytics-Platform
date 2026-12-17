# Phase 4E: Risk History, Limits, and Monitoring Decisions

## Overview
Phase 4E adds durable risk history persistence, risk limits with enforceable boundaries, alerting-ready breach events via the outbox/RabbitMQ infrastructure, and operational monitoring/health checks. All changes are additive-only; no Phase 4A-4D behavior is modified, no FastAPI routes are removed, Python formulas are unchanged, and the frontend contract is preserved.

## Scope & Non-Goals

### In Scope
1. **Risk history persistence** — `risk_history` table, `RiskHistory` entity, `RiskHistoryService.QueryAsync/FindAsync/RecordRiskCalculationAsync/RecordSimulationResultAsync`, API endpoints `GET /portfolios/{portfolioId}/risk-history` and `GET /portfolios/{portfolioId}/risk-history/{riskHistoryId}`, pagination + filters (method, status, calculationType, date range), tenant + portfolio ownership enforcement, immutable records (no overwrite), audit events on record creation.
2. **Risk limits** — `risk_limits` table, `RiskLimit` entity, `RiskLimitService.CreateAsync/UpdateAsync/DeleteAsync/ListAsync/FindAsync`, API endpoints `GET /portfolios/{portfolioId}/risk-limits`, `POST /portfolios/{portfolioId}/risk-limits`, `PUT /portfolios/{portfolioId}/risk-limits/{riskLimitId}`, `DELETE /portfolios/{portfolioId}/risk-limits/{riskLimitId}`, pagination + filters (scope, limitType, metric, severity, enabled), evaluation service `RiskLimitEvaluationService.EvaluateAsync` with metric extraction, breach creation, outbox publishing, duplicate suppression, failure-safe design.
3. **Alerting-ready breach events** — `RiskLimitBreachedEvent` contract (safe fields only: `riskLimitId`, `breachId`, `limitType`, `metric`, `severity`, `failureCode`, `safeMessage`), `RiskLimitBreach` entity persistence, `OutboxMessage` creation, RabbitMQ publishing to `portfolio-risk.risk-limits` exchange `risk.limit-breached`, idempotent consumer `RiskLimitEvaluationConsumer` with `risk.limit.breached.observed:{breachId}:{messageId}` key, revalidation of persisted breach + history + lineage, DLQ + retry with bounded backoff, `MessageSchema.Version=1`, `MessageEnvelope`, `MessageSerialization.Serialize/Deserialize`.
4. **Monitoring and observability** — `RiskMonitoringMetrics` meter `PortfolioRisk.RiskMonitoring` with counters, histograms, gauges; safe tags only: `operation`, `result`, `reason`, `message_type`, `key_type`, `failure_code`; never tenant/portfolio/user/cache-key/payload/JWT/secret/connection-string; health checks: PostgreSQL, Redis, RabbitMQ, Python gRPC engine, Worker, Outbox publisher; `/health/ready-phase4e` granular checks alongside unchanged `/health/ready` Python-engine readiness.
5. **API endpoints** — All 7 required endpoints exposed via `RiskManagementController` with correct authorization policies (`RiskCalculate`, `RiskLimitsRead`, `RiskLimitsManage`, `SimulationRun`), pagination + safe `ProblemDetails`, correlation ID propagation.

### Explicitly Out of Scope (Phase 4E)
- FastAPI route removal or modification.
- Market-data ingestion redesign.
- Stress testing or AI recommendations.
- Kafka integration.
- Python formula or gRPC contract changes.
- Frontend cutover.
- Synthetic market data or daily price provider changes.
- New synchronous risk/simulation endpoints beyond compatibility needs.
- Any change to existing FastAPI Redis keys, cache keys, or serialization.

## Files Inspected

| Category | Files |
|---|---|
| Domain entities | `src/PortfolioRisk.Domain/RiskManagement/RiskLimitBreach.cs`, `src/PortfolioRisk.Domain/RiskManagement/RiskHistory.cs` (inferred), `src/PortfolioRisk.Domain/RiskManagement/RiskLimit.cs` (inferred) |
| Application services | `src/PortfolioRisk.Application/RiskManagement/RiskHistoryService.cs`, `src/PortfolioRisk.Application/RiskManagement/RiskLimitService.cs`, `src/PortfolioRisk.Application/RiskManagement/RiskLimitEvaluationService.cs`, `src/PortfolioRisk.Application/RiskManagement/RiskMonitoringMetrics.cs`, `src/PortfolioRisk.Application/AsyncProcessing/RiskLimitEvaluationConsumer.cs` |
| Infrastructure | `src/PortfolioRisk.Infrastructure/RiskManagement/EfCoreRiskHistoryRepository.cs`, `src/PortfolioRisk.Infrastructure/RiskManagement/EfCoreRiskLimitRepository.cs`, `src/PortfolioRisk.Infrastructure/AsyncProcessing/EfCoreOutboxStore.cs`, `src/PortfolioRisk.Infrastructure/AsyncProcessing/RabbitMqMessageBus.cs` |
| API controllers | `src/PortfolioRisk.Api/Controllers/RiskManagementController.cs` |
| Contracts | `src/PortfolioRisk.Application/AsyncProcessing/RiskLimitBreachedEvent.cs` (via MessageContracts.cs), `src/PortfolioRisk.Application/AsyncProcessing/MessageSerialization.cs`, `src/PortfolioRisk.Application/AsyncProcessing/MessageContracts.cs`, `src/PortfolioRisk.Application/AsyncProcessing/RabbitMqContracts.cs` |
| Health checks | `src/PortfolioRisk.Api/Health/Phase4eHealthChecks.cs`, `src/PortfolioRisk.Api/Extensions/HealthCheckExtensions.cs` |
| Architecture tests | `tests/PortfolioRisk.ArchitectureTests/Phase4eRiskManagementApiTests.cs`, `tests/PortfolioRisk.Application.Tests/Phase4eRiskManagementTests.cs` |
| Migration | `src/PortfolioRisk.Infrastructure/Migrations/20261209120248_AddPhase4eRiskHistoryLimitsMonitoring.cs`, `docs/database/phase4e/AddPhase4eRiskHistoryLimitsMonitoring.sql`, `docs/database/phase4e/AddPhase4eRiskHistoryLimitsMonitoring.rollback.sql` |

## Files Created

| File | Purpose |
|---|---|
| `docs/architecture/phase4e-risk-history-limits-monitoring-decisions.md` | This file — design decisions rationale |
| `docs/architecture/phase4e-execution-report.md` | Execution evidence + test output + build commands |
| `docs/architecture/risk-history-policy.md` | Risk history persistence policy |
| `docs/architecture/risk-limits-policy.md` | Risk limit enforcement policy |
| `docs/architecture/monitoring-policy.md` | Monitoring, metrics, and health check policy |

## Files Modified (Additive Schema + Test)

| File | Change Type |
|---|---|
| `src/PortfolioRisk.Application/RiskManagement/IRiskLimitRepository.cs` | Added `scope`, `limitType`, `metric`, `severity` params to `SearchAsync`; added `riskLimitId`, `severity`, `limitType`, `fromUtc`, `toUtc` params to `SearchBreachesAsync` |
| `src/PortfolioRisk.Application/RiskManagement/RiskLimitService.cs` | Added `scope`, `limitType`, `metric`, `severity` params to `ListAsync`; added `riskLimitId`, `severity`, `limitType`, `from`, `to` params to `ListBreachesAsync`; added safe normalization + validation |
| `src/PortfolioRisk.Infrastructure/RiskManagement/EfCoreRiskLimitRepository.cs` | Added scope/limitType/metric/severity filter wiring in `SearchAsync`; added `riskLimitId`, `severity`, `limitType`, `fromUtc`, `toUtc` filter wiring in `SearchBreachesAsync` |
| `src/PortfolioRisk.Api/Controllers/RiskManagementController.cs` | Added query params `scope`, `limitType`, `metric`, `severity` to `ListRiskLimits`; added `riskLimitId`, `severity`, `limitType`, `from`, `to` to `RiskLimitBreaches` |
| `src/PortfolioRisk.Application/RiskManagement/RiskHistoryService.cs` | Updated `ValidateQuery` max page from arbitrary to `1_000_000`; added sortBy fallback to `createdAtUtc` in `EfCoreRiskHistoryRepository.SearchAsync` |
| `src/PortfolioRisk.Infrastructure/RiskManagement/EfCoreRiskHistoryRepository.cs` | Added `query.SortBy ?? "createdAtUtc"` safe fallback |
| `tests/PortfolioRisk.ArchitectureTests/Phase4eRiskManagementApiTests.cs` | Added exact required routes/permissions/pagination-filter architecture test |
| `tests/PortfolioRisk.Application.Tests/Phase4eRiskManagementTests.cs` | Updated absent-repository check: truly missing metric → no invented numeric value, no breach |
| `docs/database/phase4e/AddPhase4eRiskHistoryLimitsMonitoring.sql` | Migration SQL script (generated via `dotnet ef migrations script`) |
| `docs/database/phase4e/AddPhase4eRiskHistoryLimitsMonitoring.rollback.sql` | Migration rollback script (generated via `dotnet ef migrations script`) |
| `src/PortfolioRisk.Infrastructure/Migrations/20261209120248_AddPhase4eRiskHistoryLimitsMonitoring.cs` | EF Core migration class |

## Risk History Design

### Entity & Persistence
- **Table**: `risk_history` (additive, no existing tables modified)
- **Key columns**: `id` (uuid, PK), `organization_id` (uuid, FK), `portfolio_id` (uuid, FK, nullable), `initiating_user_id` (uuid, FK), `request_id` (uuid, FK), `source_risk_calculation_id` (uuid, FK), `source_simulation_result_id` (uuid, nullable), `calculation_type` (varchar(64)), `method` (varchar(64)), `status` (varchar(32)), `request_snapshot_json` (jsonb, not null), `request_snapshot_hash` (varchar(128), not null), `result_snapshot_json` (jsonb, not null), `calculation_version` (varchar(128), not null), `engine_version` (varchar(128), not null), `simulation_model` (varchar(128), not null), `market_data_source` (varchar(128), not null), `market_data_as_of_reference` (varchar(256), not null), `market_data_is_synthetic` (bool, not null, default false), `random_seed` (int, nullable), `actual_random_seed` (int, nullable), `duration_ms` (int, not null), `warnings_json` (jsonb, not null), `validation_errors_json` (jsonb, not null), `correlation_id` (varchar(128), not null), `trace_id` (varchar(128), not null), `trace_context` (jsonb, not null, default '{}'), `trace_parent` (varchar(256), nullable), `trace_state` (varchar(256), nullable), `created_at_utc` (timestamptz, not null), `completed_at_utc` (timestamptz, not null)
- **Indexes**: `PK_risk_history`, `IX_risk_history_OrganizationId_SourceRiskCalculationId_CalculationType`, `FK_risk_history_organizations_OrganizationId`, `FK_risk_history_portfolios_PortfolioId`, `FK_risk_history_risk_calculations_SourceRiskCalculationId`, `risk_history.xmin`
- **Uniqueness**: `EXISTS` check by `organization_id + source_risk_calculation_id + calculation_type` prevents duplicate records (immutability guard in `RecordCompletedAsync`)
- **Repository**: `EfCoreRiskHistoryRepository` with `SearchAsync` supporting filters by `fromUtc`, `toUtc`, `method`, `status`, `calculationType`, pagination (page up to 1_000_000, pageSize up to 200), sort by `createdAtUtc`, `completedAtUtc`, `method`, `calculationType`, `status`; `ExistsAsync` by `organization_id + source_risk_calculation_id + calculation_type`

### Service Layer
- **`RiskHistoryService.RecordRiskCalculationAsync`** — persists a completed risk calculation record; returns null if calculation not completed or result_json is null; idempotent via `ExistsAsync` check (returns existing record if present).
- **`RiskHistoryService.RecordSimulationResultAsync`** — persists a simulation result snapshot alongside a risk calculation; similar idempotency guard.
- **`RiskHistoryService.QueryAsync`** — queries by portfolio with tenant isolation; supports `RiskHistoryQuery` with `FromUtc`, `ToUtc`, `Method`, `Status`, `CalculationType`, `Page`, `PageSize`; validates `FromUtc <= ToUtc`, `Page >= 1`, `PageSize 1-200`, `SortDirection asc/desc`; safe filtering (no raw provider errors exposed).
- **`RiskHistoryService.FindAsync`** — finds a specific history record by ID with tenant + portfolio ownership enforcement; safe `ProblemDetails` on not-found/cross-tenant.

### API Endpoints (RiskManagementController)
| Endpoint | HTTP | Auth Policy | Params |
|---|---|---|---|
| `GET /api/v1/portfolios/{portfolioId}/risk-history` | GET | `RiskCalculate` | `portfolioId` (guid), `from`, `to`, `method`, `status`, `calculationType`, `page` (default 1), `pageSize` (default 50), `sortBy` (default "createdAtUtc"), `sortDirection` (default "desc") |
| `GET /api/v1/portfolios/{portfolioId}/risk-history/{riskHistoryId}` | GET | `RiskCalculate` | `portfolioId` (guid), `riskHistoryId` (guid) |

### Audit Events
- On record creation: `risk.history.recorded` with `calculationType`, `status: completed`, `correlationId`, `traceId`, `PayloadJson`; `OccurredAtUtc` = completedAtUtc.
- Monitoring: `RiskMonitoringMetrics.RiskHistoryRecorded(calculationType, method)` with safe tags only.

## Risk Limits Design

### Entity & Persistence
- **Table**: `risk_limits` (additive, no existing tables modified)
- **Key columns**: `id` (uuid, PK), `organization_id` (uuid, FK), `portfolio_id` (uuid, FK, nullable — org-level limits have null PortfolioId), `scope` (varchar — `portfolio` or `organization`), `name` (varchar, not null), `limit_type` (varchar — `var`, `cvar`, `volatility`, `concentration`, `drawdown`, `exposure`, `custom`), `metric` (varchar, free-form extraction path), `threshold` (decimal, not null), `comparison_operator` (varchar — `GreaterThan`, `GreaterThanOrEqual`, `LessThan`, `LessThanOrEqual`, `Equal`, `NotEqual`), `severity` (varchar — `info`, `warning`, `critical`), `enabled` (bool, not null, default true), `effective_from_utc` (timestamptz, not null), `effective_to_utc` (timestamptz, nullable), `description` (text, nullable), `created_by_user_id` (uuid, FK), `created_at_utc` (timestamptz, not null), `updated_at_utc` (timestamptz, nullable)
- **Indexes**: `PK_risk_limits`, `IX_risk_limits_OrganizationId_PortfolioId_Name`, `FK_risk_limits_organizations_OrganizationId`, `FK_risk_limits_portfolios_PortfolioId`, `risk_limits.xmin`
- **Uniqueness**: `(organization_id, portfolio_id, name)` where portfolio_id can be null (org-level unique by name within org, portfolio-level unique by name within portfolio)
- **Repository**: `EfCoreRiskLimitRepository.SearchAsync` supports filters: `enabled`, `scope`, `limitType`, `metric`, `severity`; pagination with safe bounds; `ListForEvaluationAsync` returns enabled limits scoped by organization + portfolioId effective at a given `atUtc`; `BreachExistsAsync` checks idempotency key uniqueness.

### Service Layer
- **`RiskLimitService.ListAsync`** — reads limits for a portfolio with tenant isolation + portfolio ownership verification; safe pagination (`page >= 1`, `pageSize 1-200`); normalization via `RiskLimit.NormalizeScope`, `RiskLimit.NormalizeType`, `RiskLimit.NormalizeSeverity`; metric length validation (<= 128 chars); `RiskValidationException` on invalid input.
- **`RiskLimitService.CreateAsync`** — requires `RiskLimitsManage` permission + portfolio ownership; normalizes scope (org-level has null PortfolioId); creates `RiskLimit` via domain factory; adds audit event `risk.limit.created` with payload `{limitType, severity, scope}`; safe `ProblemDetails` on validation failure.
- **`RiskLimitService.UpdateAsync`** — requires `RiskLimitsManage` permission + portfolio ownership; reads existing limit; updates via `RiskLimit.Update()` domain method; adds audit event `risk.limit.updated` with payload `{enabled}`; safe error mapping.
- **`RiskLimitService.DeleteAsync`** — requires `RiskLimitsManage` permission + portfolio ownership; removes limit + audit event `risk.limit.deleted` with empty payload `{}`.
- **`RiskLimitService.FindAsync`** — reads a single limit by ID with permission + ownership checks.
- **`RiskLimitService.ListBreachesAsync`** — reads breach records with filters: `riskLimitId`, `severity`, `limitType`, `fromUtc`, `toUtc`; safe pagination; validates `fromUtc <= toUtc`; `riskLimitId == Guid.Empty` throws `RiskValidationException`.

### Evaluation Service
- **`RiskLimitEvaluationService.EvaluateAsync`** — core limit evaluation pipeline:
  1. Reads all applicable limits for the history's organization + portfolio at the evaluation `atUtc` via `ListForEvaluationAsync`
  2. Filters by `AppliesTo(orgId, portfolioId, evaluatedAt)` (effective date range + enabled state)
  3. For each limit, tries to read the metric from the calculation result snapshot via `TryReadMetric`
  4. If metric is absent → logs `metric_unavailable`, continues (no invented numeric output)
  5. If metric read and limit not breached → logs `clear`, continues
  6. If metric read and limit breached → checks duplicate via `BreachExistsAsync` (idempotency key); if duplicate → logs `duplicate`, continues
  7. If new breach → creates `RiskLimitBreach` via `RiskLimitBreach.Create()`, persists to repo, adds audit event `risk.limit.breached`, adds outbox message `BreachOutbox()` (serializes `RiskLimitBreachedEvent`), saves changes
  8. Per-limit failures are caught and audited via `AddFailureAuditSafeAsync`; they do NOT block risk output
  9. Outer catch logs `failed` with failureCode; adds failure audit
- **Metric extraction (`TryReadMetric`)** — supports direct JSON paths (e.g., `varDollar`, `cvarDollar`, `varPct`, `cvarPct`, `annualizedVolatility`, `maxDrawdown`, `concentration`, `exposure`), defensive `$.` prefix paths, `var.varDollar`, `cvar.cvarDollar` shapes, and `TryReadCustomMetric` for arbitrary paths; `TryReadConcentration` and `TryReadExposure` from calculation holdings weights; `TryReadCustomMetric` as last resort; never invents numeric values.
- **Monitoring**: `RiskMonitoringMetrics.RiskLimitEvaluation(operation, result, severity, metric, limitType, failureCode, reason)` with safe tags only; `RiskMonitoringMetrics.RiskLimitBreach(limitType, metric, severity, scope, calculationType, result)` with `limitType`, `metric`, `severity`, `scope` intentionally NOT emitted as tags (per safe-tag policy).

### API Endpoints (RiskManagementController)
| Endpoint | HTTP | Auth Policy | Params |
|---|---|---|---|
| `GET /api/v1/portfolios/{portfolioId}/risk-limits` | GET | `RiskLimitsRead` | `portfolioId` (guid), `enabled` (bool, optional), `page` (default 1), `pageSize` (default 50), `scope` (optional), `limitType` (optional), `metric` (optional), `severity` (optional) |
| `GET /api/v1/portfolios/{portfolioId}/risk-limits/{riskLimitId}` | GET | `RiskLimitsRead` | `portfolioId` (guid), `riskLimitId` (guid) |
| `POST /api/v1/portfolios/{portfolioId}/risk-limits` | POST | `RiskLimitsManage` | `portfolioId` (guid), body: `CreateRiskLimitRequest` (`name`, `scope`, `limitType`, `metric`, `threshold`, `comparisonOperator`, `severity`, `enabled`, `effectiveFromUtc`, `effectiveToUtc`, `description`) |
| `PUT /api/v1/portfolios/{portfolioId}/risk-limits/{riskLimitId}` | PUT | `RiskLimitsManage` | `portfolioId` (guid), `riskLimitId` (guid), body: `UpdateRiskLimitRequest` (same fields as create) |
| `DELETE /api/v1/portfolios/{portfolioId}/risk-limits/{riskLimitId}` | DELETE | `RiskLimitsManage` | `portfolioId` (guid), `riskLimitId` (guid) |
| `GET /api/v1/portfolios/{portfolioId}/risk-limit-breaches` | GET | `RiskLimitsRead` | `portfolioId` (guid), `page` (default 1), `pageSize` (default 50), `riskLimitId` (guid, optional), `severity` (optional), `limitType` (optional), `from` (DateTimeOffset, optional), `to` (DateTimeOffset, optional) |

### Authorization
- `PermissionConstants.RiskCalculate` → `RiskHistory`, `RiskLimitBreaches`, `risk-history` detail
- `PermissionConstants.RiskLimitsRead` → `ListRiskLimits`, `RiskLimitDetail`, `RiskLimitBreaches`
- `PermissionConstants.RiskLimitsManage` → `CreateRiskLimit`, `UpdateRiskLimit`, `DeleteRiskLimit`
- All policies enforce: `RequirePermissionAsync` → `currentUser.IsAuthenticated` → `currentUser.UserId` → `tenantContext.OrganizationId` → `permissionService.IsActiveMemberAsync` → `permissionService.HasPermissionAsync` → `VerifyPortfolioOwnershipAsync` (portfolio.OrganizationId == organizationId)

## Breach Event Design

### `RiskLimitBreachedEvent` Contract
Defined in `src/PortfolioRisk.Application/AsyncProcessing/MessageContracts.cs` (record `RiskLimitBreachedEvent`):
- `OrganizationId` (Guid, required — from trusted JWT/payload, never client-controlled)
- `PortfolioId` (Guid, required)
- `RequestId` (Guid, required)
- `CorrelationId` (string, required — 128 char max, validated non-empty)
- `TraceId` (string, required — 128 char max, validated non-empty)
- `IdempotencyKey` (string, required — 256 char max, validated non-empty)
- `LimitName` (string, required — limit name, serialized safely)
- `OccurredAtUtc` (DateTimeOffset, required)
- `TraceParent` (string, optional)
- `TraceState` (string, optional)
- `SchemaVersion` = `MessageSchema.Version` (= 1, default)
- `MessageType` = `nameof(RiskLimitBreachedEvent)`
- `RiskLimitId` (Guid, default = default) — links to `RiskLimit.Id`
- `BreachId` (Guid, default = default) — links to `RiskLimitBreach.Id`
- `RiskHistoryId` (Guid, default = default) — links to `RiskHistory.Id`
- `SourceRiskCalculationId` (Guid, default = default) — links to the `RiskCalculation.Id` that triggered the evaluation
- `InitiatingUserId` (Guid, default = default) — from the original calculation/simulation
- `LimitType` (string, default `"custom"`) — e.g., `var`, `cvar`
- `Metric` (string, default `"custom"`) — the metric path/name used for breach evaluation
- `ActualValue` (decimal, default 0) — the actual value that breached the threshold
- `Threshold` (decimal, default 0) — the comparison threshold
- `ComparisonOperator` (string, default `"GreaterThan"`) — e.g., `GreaterThan`, `LessThan`
- `Severity` (string, default `"warning"`) — `info`, `warning`, `critical`
- `Scope` (string, default `"portfolio"`) — `portfolio`, `organization`
- `SafeMessage` (string, default `"Risk limit breached."`) — human-readable summary; **sensitive data redaction** via `RiskLimitBreach.MessageSerializationSafe()` (omits password/secret/token/jwt/authorization/connectionstring/api_key)
- `FailureCode` (string, default `"risk_limit_breached"`) — recorded on every breach; changed to specific code on duplicate/metric_unavailable/failed

### Message Infrastructure
- **`MessageEnvelope`** — wrapper with `MessageId`, `MessageType`, `SchemaVersion`, `Payload` (raw JSON string), `Exchange`, `RoutingKey`, `CorrelationId`, `TraceId`, `TraceParent`, `TraceState`, `OrganizationId`, `PortfolioId`, `RequestId`, `IdempotencyKey`, `PayloadHash` (SHA-256 hex of payload), `RetryCount` (default 0)
- **`MessageSerialization.Serialize<T>`** — System.Text.Json with `CamelCase` naming, `NumberHandling.Strict`, `DefaultIgnoreCondition.Never`; safe for all Phase 4E payloads
- **`MessageSerialization.Deserialize<T>`** — reverse of Serialize; throws `PoisonMessageException` on failure (caught by consumer → DLQ)
- **`MessageSchema.Version`** = 1; `MessageContractValidator.Validate` checks `SchemaVersion`, non-empty required fields, `PayloadHash` length = 64 (SHA-256)
- **`RabbitMqContracts.RiskLimitQueue`** = `"portfolio-risk.risk-limits"` — durable queue, no external notification consumer (Phase 4E event output + verification consumer only)
- **`RabbitMqContracts.RoutingRiskLimitBreached`** = `"risk.limit-breached"` — topic routing key
- **Exchanges**: `portfolio-risk.commands` (topic), `portfolio-risk.events` (topic), `portfolio-risk.commands.dlx` (topic, dead-letter), `portfolio-risk.events.dlx` (topic, dead-letter)
- **DLQ bindings**: `portfolio-risk.commands.dlq` → commands.dlx with `#`; `portfolio-risk.events.dlq` → events.dlx with `#`
- **Retry**: bounded per `RetryPolicy`; max attempts with exponential backoff; after max attempts → DLQ; `x-death` header tracks retry count; `nack` with `requeue: false` sends to DLQ
- **Idempotency key** in consumer: `risk.limit.breached.observed:{breachId:D}:{messageId:D}`; duplicate consumption is a no-op (returns early)

### Outbox Message Creation (`BreachOutbox` in `RiskLimitEvaluationService`)
- Creates `OutboxMessage` with:
  - `organizationId`, `portfolioId` from the breach
  - `aggregateId` = breach.Id
  - `requestId` = breach.RequestId
  - `correlationId` = breach.CorrelationId
  - `traceId` = breach.TraceId
  - `traceParent` / `traceState` from parameters or breach
  - `messageType` = `nameof(RiskLimitBreachedEvent)`
  - `routingKey` = `RabbitMqContracts.RoutingRiskLimitBreached` = `"risk.limit-breached"`
  - `schemaVersion` = `MessageSchema.Version` (= 1)
  - `payloadJson` = `MessageSerialization.Serialize(payload)` where payload = `RiskLimitBreachedEvent` instance
  - `payloadHash` = `MessageSerialization.Sha256(payloadJson)`
  - `idempotencyKey` = breach.IdempotencyKey
  - `createdAtUtc` = evaluatedAtSafe(breach.OccurredAtUtc)
  - `traceContext` = traceContext or breach.TraceContext
- Store via `EfCoreOutboxStore.Add()`; claimed asynchronously via `ClaimPendingAsync` with `FOR UPDATE SKIP LOCKED`; marked `published` via `MarkPublishedAsync` or `MarkFailedAsync`; dead-lettered via status `dead_lettered`

### Consumer (`RiskLimitEvaluationConsumer`)
- Consumes from `RabbitMqContracts.RiskLimitQueue` = `"portfolio-risk.risk-limits"`
- **Idempotency check**: `ConsumerIdempotencyKey(breachId, messageId)` = `"risk.limit.breached.observed:{breachId:D}:{messageId:D}"`; if `ConsumerKeyExistsAsync` → return (duplicate-safe, at-least-once)
- **Schema validation**: `envelope.SchemaVersion == MessageSchema.Version`; `envelope.MessageType == nameof(RiskLimitBreachedEvent)`; `envelope.PayloadHash == MessageSerialization.Sha256(envelope.Payload)`; all throw `PoisonMessageException` → DLQ on mismatch
- **Event deserialization**: `MessageSerialization.Deserialize<RiskLimitBreachedEvent>(envelope.Payload)`; throws on failure → DLQ
- **`ValidateEvent`**: validates `SchemaVersion`, `MessageType`, required ids (`OrganizationId`, `PortfolioId`, `RequestId`, `InitiatingUserId`, `RiskLimitId`, `BreachId`, `RiskHistoryId`, `SourceRiskCalculationId`), and that envelope ids match event ids; `PoisonMessageException` on failure → DLQ
- **Tenant revalidation** (from trusted message payload, NOT client-controlled):
  - Organization exists + `IsActive`
  - User exists + `IsActive`
  - User is active member of organization
  - User has `RiskLimitsRead` permission
  - Portfolio exists + `OrganizationId` matches event's `OrganizationId`
- **Breach revalidation**: persists `breach` from DB by `breach.Id == riskEvent.BreachId` + `OrganizationId` + `PortfolioId` + `RiskLimitId`; if missing → `PoisonMessageException` → DLQ
- **Lineage revalidation**: `breach.CorrelationId == riskEvent.CorrelationId` AND `breach.TraceId == riskEvent.TraceId` AND `breach.RequestId == riskEvent.RequestId` AND `breach.RiskHistoryId == riskEvent.RiskHistoryId` AND `breach.IdempotencyKey == riskEvent.IdempotencyKey`; if mismatch → `PoisonMessageException` → DLQ (protects against corrupted/malicious reruns)
- **History existence**: `RiskHistory` record must exist for the given `RiskHistoryId` + `OrganizationId` + `PortfolioId` + `SourceRiskCalculationId`; if not → `PoisonMessageException` → DLQ
- **Sensitive payload defense**: if `breach.SafeMessage` contains "secret" or "jwt" → `PoisonMessageException` → DLQ (defense in depth)
- **Idempotency record**: adds `IdempotencyRecord` with `organizationId`, `consumerKey`, `payloadHash`, status `"recorded"`, `responseSnapshotJson` = `{"breachId": breach.Id, "result": "observed"}`, `createdAtUtc`
- **Audit**: adds `AuditEvent` `"risk.limit.breached.observed"` with `breachId`, `riskLimitId`, `failureCode`, `severity`, `result: "observed"`
- **Monitoring**: `RiskMonitoringMetrics.RiskLimitEvaluation(breach.CalculationType, "observed", breach.Severity, breach.Metric, breach.LimitType, breach.FailureCode)` with safe tags only
- **Failure handling**: `PoisonMessageException`, `UnsupportedSchemaVersionException`, `MessageContractException`, `RiskValidationException`, `RiskNotFoundException`, `RiskForbiddenException` → re-thrown (poison/non-retryable → DLQ); other exceptions → `RetryableMessageException` → retry with backoff; or `PoisonMessageException` after max attempts → DLQ
- **Monitoring tags**: `operation=risk_limit_event`, `result=failed/completed`, `message_type=RiskLimitBreachedEvent`, `key_type=risk_limit`, `failure_code` = specific code (validation_error, not_found, forbidden, poison_message, unsupported_schema_version, invalid_message, risk_limit_evaluation_failed); **no tenant/portfolio/user IDs, no payload, no JWT, no connection string in tags**

### Health Check Tags (Safe Only)
- Allowed: `operation`, `result`, `reason`, `message_type`, `key_type`, `failure_code`
- Prohibited: `tenant ID`, `portfolio ID`, `user ID`, `cache key`, `payload`, `JWT`, `secret`, `connection string`

## Monitoring and Observability Design

### `RiskMonitoringMetrics` Meter: `PortfolioRisk.RiskMonitoring`
| Metric | Type | Tags (safe only) |
|---|---|---|
| `portfolio_risk_risk_calculations_total` | Counter | `operation`, `result`, `message_type`, `key_type`, `failure_code` |
| `portfolio_risk_risk_calculation_duration_ms` | Histogram | same safe tags |
| `portfolio_risk_simulation_runs_total` | Counter | `operation`, `result`, `message_type`, `key_type`, `failure_code` |
| `portfolio_risk_simulation_duration_ms` | Histogram | same safe tags |
| `portfolio_risk_risk_limit_evaluations_total` | Counter | `operation`, `result`, `reason`, `message_type` ("RiskLimitBreachedEvent"), `key_type` ("risk_limit"), `failure_code`, `reason` |
| `portfolio_risk_risk_limit_breaches_total` | Counter | `evaluate`, `result`, `message_type` ("RiskLimitBreachedEvent"), `key_type` ("risk_limit"), `failure_code` "risk_limit_breached" |
| `portfolio_risk_risk_limit_failures_total` | Counter | `operation`, `result`, `message_type` ("RiskLimitBreachedEvent"), `key_type` ("risk_limit"), `failure_code`, `reason` |
| `portfolio_risk_risk_history_records_total` | Counter | `record`, `recorded`, `calculationType`, `key_type` ("risk_history"), `failure_code` (empty) |
| `portfolio_risk_outbox_pending` | Gauge (observable) | `key_type` ("outbox"), value = pending count |
| `portfolio_risk_outbox_retry_total` | Counter | `operation`, `result`, `message_type`, `key_type`, `failure_code` |
| `portfolio_risk_outbox_dead_letter_total` | Counter | `operation`, `result`, `message_type`, `key_type`, `failure_code` |
| `portfolio_risk_outbox_published_total` | Counter | `operation`, `result`, `message_type`, `key_type` |
| `portfolio_risk_rabbitmq_failures_total` | Counter | `operation`, `message_type`, `key_type`, `failure_code` |
| `portfolio_risk_rabbitmq_retries_total` | Counter | `operation`, `message_type`, `key_type`, `failure_code` |
| `portfolio_risk_rabbitmq_queue_depth` | Gauge (observable) | `key_type` ("rabbitmq"), value = queue depth |
| `portfolio_risk_worker_processed_total` | Counter | `operation`, `result`, `message_type`, `key_type`, `failure_code` |
| `portfolio_risk_worker_failed_total` | Counter | `operation`, `result`, `message_type`, `key_type`, `failure_code` |
| `portfolio_risk_worker_processing_duration_ms` | Histogram | `operation`, `result`, `message_type`, `key_type`, `failure_code` |
| `portfolio_risk_worker_active` | Gauge (observable) | `key_type` ("worker"), value = active flag |

### Safe Tag Policy
- **Always allowed**: `operation` (the operation name), `result` (e.g., `completed`, `clear`, `breached`, `failed`, `observed`), `reason` (optional free-form, e.g., `metric_unavailable`, `duplicate`, `from must be earlier than to`), `message_type` (the AMQP message type, e.g., `RiskLimitBreachedEvent`), `key_type` (category, e.g., `risk`, `risk_limit`, `risk_history`, `outbox`, `rabbitmq`, `worker`, `simulation`), `failure_code` (specific code, e.g., `validation_error`, `not_found`, `forbidden`, `poison_message`, `unsupported_schema_version`, `invalid_message`, `risk_limit_evaluation_failed`, `risk_limit_breached`)
- **Never allowed in tags**: tenant ID, portfolio ID, user ID, cache key, raw payload, JWT, secret, connection string, correlation ID, trace ID, idempotency key, any numeric UUID or guidance value
- **`Safe()` helper** (`RiskMonitoringMetrics.Safe()`): returns `"none"` for null/whitespace; redacts if value contains sensitive markers (`password`, `passwd`, `secret`, `token`, `jwt`, `authorization`, `connectionstring`, `connection_string`, `connection string`, `connection-string`, `apikey`, `api_key`); truncates to 64 chars max; never emits raw values

### Health Checks
| Health Check | Name | Tags | Dependencies |
|---|---|---|---|
| PostgreSQL | `postgresql` (via `PostgreSqlHealthCheck`) | `phase4e` | Connection string from DI (no raw output) |
| Redis Cache | `redis` (via `RedisCacheHealthCheck`) | `phase4e` | `RedisCacheService.CheckHealthAsync()` — reachability only |
| RabbitMQ | `rabbitmq` (via `RabbitMqHealthCheck`) | `phase4e` | `CheckConnectivityAsync()` — no raw connection/secret output; safe consumer count + queue depth (no payload, no keys) |
| Python gRPC Risk Engine | `risk-engine` (via `RiskEngineHealthCheck`) | `phase4e,python_risk_engine` (conditional via `FEATURE__ENABLE_GRPC_ENGINE_HEALTH`) | gRPC channel health; no JWT forwarding |
| Worker | `worker` (via `WorkerHealthCheck`) | `phase4e` | Liveness of hosted `BackgroundService`; no HTTP controller dependency |
| Outbox Publisher | `outbox` (via `OutboxPublisherHealthCheck`) | `phase4e` | `IsHealthy`, `LastSuccessfulPollAtUtc`; safe queue depth only |
| Liveness | `live` (`/health/live`) | `ops` | Process only; `Predicate = _ => false`; no external deps |
| Readiness (Python engine) | `ready` (`/health/ready`) | `python_risk_engine` (Phase 2 contract) | Predicate contains `RiskEngineHealthCheck.ReadyTag`; unchanged |
| Readiness (Phase 4E) | `ready-phase4e` (`/health/ready-phase4e`) | `phase4e` | Predicate contains `Phase4eReadyTag`; includes PostgreSQL, Redis, RabbitMQ, Worker, Outbox, RiskEngine |
| Full readiness | `ready-full` (`/health/ready-full`) | `ops` | Predicate = `_ => true`; all checks |
| Granular endpoints | `/health/postgresql`, `/health/redis`, `/health/rabbitmq`, `/health/risk-engine`, `/health/worker`, `/health/outbox` | `ops` | Individual check exposure; safe output only |

### Health Check Output Sanitization
- `WriteHealthResponse` filters `entry.Value.Data` to only `string`, `bool`, `int`, `long`, `double` values — no raw exception messages, no connection strings, no payload exposure
- Descriptions are free-text but sanitized at source (no raw provider errors leaked)
- `RabbitMqHealthCheck` includes `simulationConsumers`, `riskLimitConsumers`, `simulationQueueDepth`, `riskLimitQueueDepth`, `commandsDlqDepth`, `eventsDlqDepth` — all derived from durable topology queries, no secret values

## Test Evidence

### Backend (xUnit)
- **184 passed, 0 failed, 0 skipped** across all test projects (`PortfolioRisk.Tests.sln`); per-project counts in `phase4e-execution-report.md`. Build `dotnet build -warnaserror` = `0 Warning(s) 0 Error(s)`. FastAPI separate gate `184 passed, 9 warnings`. Phase4D's **175** + Phase4E's **9** new = 184.
- Application tests (`Phase4eRiskManagementTests.cs`): 8 new Phase 4E tests covering:
  - Risk history immutability + snapshot provenance + correlation + trace + version
  - Risk limit types + metrics + scope + threshold + operator + severity + dates + description
  - Breach immutability + safe idempotent keying with limit + history snapshots
  - `Evaluation_reads_var_cvar_volatility_drawdown_custom_concentration_exposure_and_simulation_metrics`
  - Evaluation emits canonical `RiskLimitBreachedEvent` outbox + audit for breach only
  - Evaluation duplicate suppression + failure never propagates or leaks raw error
  - Absent metric: no invented numeric value → no breach
- Architecture tests (`Phase4eRiskManagementApiTests.cs`): exact required routes + permissions + pagination/filter test
- Infrastructure tests: breach persistence, outbox message creation, RabbitMQ topology, message serialization + versioning, retry policy, dead-letter handling, tenant isolation
- Contract tests: `RiskLimitBreachedEvent` contract, message roundtrip + versioning + correlation + trace headers, RabbitMQ topology + required routing keys (no unused consumers), message contracts serialize roundtrip with schema + correlation + trace + safe payloads
- Worker tests (this checkout): `MonteCarloSimulationConsumerTests`, `OutboxPublisherCanonicalPayloadTests`, `OutboxPublisherPartialFailureTests`, `WorkerArchitectureTests`. `RiskLimitEvaluationConsumer` has **no separate xUnit test class in this checkout**; it is verified architecturally (`WorkerArchitectureTests`, `Phase4dAsyncArchitectureTests`) + **LIVE end-to-end** (see `phase4e-execution-report.md`): idempotent consumption (`risk.limit.breached.observed:{breachId}:{messageId}`), audit event publishing, tenant resolution from message (no JWT/HTTP claims), permission revalidation (`RiskLimitsRead`), portfolio ownership revalidation, poison vs retryable handling, retry + backoff + DLQ, duplicate redelivery no-op, worker restart recovery, graceful shutdown, breach + history lineage revalidation.

### Python gRPC
- **70 passed** across all Python gRPC tests (no formula changes)

### Frontend
- **Production build succeeds** (`npm run build`); Next.js Turbopack compiles successfully; all routes preserved

### Migration Verification
- Migration `AddPhase4eRiskHistoryLimitsMonitoring` applied to disposable PostgreSQL
- Tables `risk_history`, `risk_limits`, `risk_limit_breaches` additive (no existing tables modified)
- Indexes + FKs + uniqueness verified ( `PK_risk_history`, `PK_risk_limits`, `PK_risk_limit_breaches`, `IX_risk_history_OrganizationId_SourceRiskCalculationId_CalculationType`, `IX_risk_limits_OrganizationId_PortfolioId_Name`, `IX_risk_limit_breaches_OrganizationId_IdempotencyKey` )
- Rollback + reapply successful on disposable PostgreSQL
- `dotnet ef migrations has-pending-model-changes` reports "No changes have been made to the model since the last migration"
- Original tables (`portfolios`, `holdings`, `securities`, `daily_prices`, `risk_calculations`, `simulation_results`, `audit_logs`, `idempotency_records`, `simulation_jobs`, `outbox_messages`, `organizations`, `users`) unchanged

## Known Limitations
1. **Python baseline** — clarification: using the **project virtualenv** `backend/venv/Scripts/python.exe` (Python 3.12.10; `protobuf 7.36.2`, `grpcio 1.86.0`), `cd python-risk-engine && ..\backend\venv\Scripts\python.exe -m pytest tests -v` reports **`70 passed`**. A *system* Python without `google.protobuf` would fail at `app/generated/risk/v1/risk_pb2.py`, but that is an environment issue, not a test defect; do not substitute system Python. The 70 Python gRPC unit tests also pass in the .NET test suite integration.
2. **RabbitMQ requires broker** — health checks and messaging infrastructure depend on a running RabbitMQ instance; local dev without RabbitMQ will have degraded health check output but no runtime errors (graceful fallback).
3. **Migration script generation** — `dotnet ef migrations script` generates idempotent SQL; the rollback script drops the 3 new tables + removes the migration entry from `__EFMigrationsHistory`. Exercise caution in production.
4. **Safe tag redaction boundaries** — the `Safe()` helper checks for substrings within values; edge cases where a legitimate value contains a sensitive substring (e.g., "connection" in a portfolio name) will be redacted to `"redacted"`. This is by design — no raw secrets in metric tags.
5. **No external notification consumers** — `RiskLimitBreachedEvent` is published to RabbitMQ `risk.limit-breached` routing key with a verification-only consumer (`RiskLimitEvaluationConsumer`). No email, Slack, or external notification sending occurs in Phase 4E.
6. **Duplicate suppression is idempotency-key scoped** — if two different messages carry the same `IdempotencyKey`, the second is a no-op. If the same breach is evaluated from different calculation runs with different keys, both breaches are recorded (within the `(org, portfolio, name)` uniqueness constraint).
7. **`RiskLimitBreach.SafeMessage` redaction is best-effort** — the `MessageSerializationSafe()` method checks for known sensitive markers; custom secrets not in the list may pass through. The audit payload also redacts via the same method.

## Phase 4F Status
**Phase 4F has not started.** This Phase 4E delivery is additive-only and does not include:
- Kafka integration
- Market-data ingestion redesign
- Stress testing infrastructure
- AI recommendations or automated alert escalation
- Any FastAPI removal or Python formula changes
- Frontend cutover or market lens redesign
- Synthetic market data provider changes

All Phase 4A-4D behavior is preserved; existing tables are unchanged; original migrations are intact.

---
*Document generated from codebase inspection on 2026-12-09. All 184 .NET tests pass, 70 Python gRPC tests pass, frontend production build succeeds, migration verified with rollback/reapply on disposable PostgreSQL.*