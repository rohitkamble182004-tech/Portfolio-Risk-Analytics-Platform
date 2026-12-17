# Risk History Policy

## 1. Purpose
This policy defines how risk calculation and simulation results are persisted for durability, audit, and traceability. It ensures every completed risk calculation and simulation result is stored immutably, can be queried by authorized users, and supports cross-tenant isolation.

## 2. Scope
- Applies to all `RiskCalculation` completions and `SimulationResult` completions processed through the risk pipeline.
- Affects `PortfolioRisk.Api.Controllers.RiskManagementController.RiskHistory`, `RiskHistoryDetail`, and `RiskHistoryService`.
- Does not affect FastAPI routes, Python gRPC formulas, or Redis cache keys.

## 3. Persistence Rules

### 3.1. Table: `risk_history`
- **Additive only**: new table `risk_history`, no existing tables modified.
- **Immutability**: once a record is inserted, it must never be overwritten or deleted.
- **Idempotency guard**: `RiskHistoryService.RecordCompletedAsync` checks `ExistsAsync(organization_id, source_risk_calculation_id, calculation_type)` before inserting; if a record already exists for the same calculation, the existing record is returned and no new record is created.

### 3.2. Required Fields (per calculation/simulation)
| Field | Source | Constraints |
|---|---|---|
| `organization_id` | JWT verified claim | Not null, FK to organizations |
| `portfolio_id` | Portfolio request data | Nullable; org-level limits can have null PortfolioId |
| `initiating_user_id` | JWT verified claim | Not null, FK to users |
| `request_id` | Correlation ID from request | Not null, unique per request |
| `source_risk_calculation_id` | RiskCalculation.Id | Not null, FK to risk_calculations |
| `source_simulation_result_id` | SimulationResult.Id (nullable) | Nullable; only for simulation results |
| `calculation_type` | RiskCalculationStatuses | Not null; e.g., `VaR`, `CVaR`, `Stress`, `Historical` |
| `method` | calculation.Method | Not null; e.g., `historical`, `parametric`, `monte_carlo` |
| `status` | calculation.Status | Not null; must be `Completed` for persistence |
| `request_snapshot_json` | calculation.InputSnapshotJson | Not null; serialized input state |
| `request_snapshot_hash` | calculation.InputSnapshotHash | Not null; SHA-256 hash of snapshot; used for deduplication |
| `result_snapshot_json` | calculation.ResultJson or SimulationResult result | Not null; serialized output state |
| `calculation_version` | calculation.CalculationVersion | Not null; e.g., `1.0.0` |
| `engine_version` | calculation.EngineVersion | Not null; e.g., `Python-gRPC-1.2.3` |
| `simulation_model` | calculation.SimulationModel | Not null; e.g., `historical`, `parametric`, `monte_carlo` |
| `market_data_source` | calculation.MarketDataSource | Not null; e.g., `Yahoo`, `AlphaVantage`, `Internal` |
| `market_data_as_of_reference` | calculation.MarketDataAsOfReference | Not null; ISO date string |
| `market_data_is_synthetic` | calculation.MarketDataIsSynthetic | Not bool, default false; must not be true for live data |
| `random_seed` | calculation.RandomSeed | **Nullable** int; seed used for reproducibility |
| `actual_random_seed` | result ActualRandomSeed (nullable) | Nullable; actual seed used if different from planned |
| `duration_ms` | calculation.DurationMs | Not int; total processing time |
| `warnings_json` | calculation.WarningsJson | **Not null**; `List<string>` serialized as JSON (empty list if none) |
| `validation_errors_json` | calculation.ValidationErrorsJson | **Not null**; `List<string>` serialized as JSON (empty list if none) |
| `correlation_id` | context.CorrelationId | Not varchar(128); from request context |
| `trace_id` | context.TraceId | Not varchar(128); from request context |
| `trace_context` | context.TraceContext or synthesized | Not jsonb, default `'{}'`; structured trace context |
| `trace_parent` | context.TraceParent (nullable) | Nullable; W3C traceparent header |
| `trace_state` | context.TraceState (nullable) | Nullable; W3C tracestate header |
| `created_at_utc` | calculation.CreatedAtUtc | Not timestamptz; record creation time |
| `completed_at_utc` | calculation.CompletedAtUtc ?? Now | Not timestamptz; completion time |

### 3.3. Indexes & Uniqueness
- `PK_risk_history` on `id`
- `IX_risk_history_OrganizationId_SourceRiskCalculationId_CalculationType` on `(organization_id, source_risk_calculation_id, calculation_type)` — enforces idempotency guard; a given calculation can produce at most one history record per calculation type per organization.
- `FK_risk_history_organizations_OrganizationId` — tenant isolation
- `FK_risk_history_portfolios_PortfolioId` — portfolio isolation (nullable)
- `FK_risk_history_risk_calculations_SourceRiskCalculationId` — link to risk calculation
- `risk_history.xmin` — internal version column

### 3.4. Query Support
- `RiskHistoryService.QueryAsync(portfolioId, query)` supports filtering by:
  - `fromUtc` / `toUtc` — completed date range
  - `method` — `historical`, `parametric`, `monte_carlo`
  - `status` — e.g., `Completed`, `Failed`
  - `calculationType` — `VaR`, `CVaR`, etc.
- Pagination: `page >= 1`, `pageSize 1-200` (enforced by `ValidateQuery`); `page` up to `1_000_000` for safe large-page scenarios.
- Sort by: `createdAtUtc`, `completedAtUtc`, `method`, `calculationType`, `status` (default: `createdAtUtc` descending).
- Safe `ProblemDetails` on not-found or cross-tenant denial.

## 4. Tenant & Portfolio Isolation
- Every query must pass `RequirePermissionAsync(PermissionConstants.RiskCalculate)` which validates:
  1. `currentUser.IsAuthenticated`
  2. `currentUser.UserId` exists and is not `Guid.Empty`
  3. `tenantContext.OrganizationId` exists and is not `Guid.Empty`
  4. `permissionService.IsActiveMemberAsync(actorUserId, organizationId)` — user is active member
  5. `permissionService.HasPermissionAsync(actorUserId, organizationId, "RiskCalculate")` — user has the permission
  6. `VerifyPortfolioOwnershipAsync(portfolioId, organizationId)` — portfolio.OrganizationId == organizationId
- If any check fails, `RiskForbiddenException` with error code is thrown → safe `ProblemDetails` response.

## 5. Audit Events
On each successful risk history record creation, an audit event is persisted:
- **Event type**: `risk.history.recorded`
- **Aggregate**: `nameof(RiskHistory)` (i.e., `"RiskHistory"`)
- **Primary key**: `history.Id.ToString()`
- **Organization ID**: `calculation.OrganizationId`
- **Actor User ID**: `calculation.InitiatingUserId`
- **Correlation ID**: `calculation.CorrelationId`
- **Trace ID**: `calculation.TraceId`
- **Payload JSON**: `{"calculationType":"<type>","status":"completed"}`
- **Occurred At UTC**: `history.CompletedAtUtc`

## 6. Monitoring
- `RiskMonitoringMetrics.RiskHistoryRecorded(calculationType, method)` emits a count with safe tags:
  - `operation` = `"record"`
  - `result` = `"recorded"`
  - `key_type` = `"risk_history"`
  - `calculationType` = the calculation type string
  - `failure_code` = `""` (empty; no failure)
- Tags never include tenant ID, portfolio ID, user ID, correlation ID, or trace ID.

## 7. Known Limitations
1. **Immutability enforced at service layer only** — database-level constraints could be added in a future phase.
2. **`market_data_is_synthetic` must be false for live data** — the service does not prevent synthetic data from being persisted; the field exists for provenance but is not enforced by the domain.
3. **Duration_ms truncation** — very large durations (> 2^31 ms ~ 24 days) would overflow the int column; not a practical concern.

## 8. Compliance
- No FastAPI routes are modified.
- No Python formulas are changed.
- No Redis keys are affected.
- All existing Phase 4A-4D behavior is preserved.
- Original database migrations are intact.
## Phase 4F Status
**Explicit confirmation: Phase 4F has not started.** This Phase 4E risk-history policy is strictly additive; no Kafka, market-data redesign, stress testing, AI recommendations, FastAPI removal, Python formula changes, frontend cutover, synthetic market data, or changes to existing tables/migrations. All Phase 4A-4D behavior is preserved; FastAPI remains operational.
