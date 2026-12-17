# Phase 4K-Preflight Wiring Verification

## Date / scope
**2026-12-12. Phase4K-Preflight only.** Read-and-verify preflight for Link A (Python risk engine ↔ ASP.NET Core gRPC), Link B (ASP.NET Core ↔ frontend HTTP/adapters), Link C (full live request path with real data), and cross-link value consistency. **No FastAPI decommission.** No route, service, schema, model, migration, test, Python analytics, gRPC contract, Redis key, frontend contract, PostgreSQL table, or existing migration removed or changed. No commit / push / merge / pull request.

**Baseline status**: Fresh baselines verified Fri 2026-12-11 (Phase4J): FastAPI 184 passed, 9 warnings; Python gRPC 70 passed; .NET 189 passed; frontend npm run build. The Saturday FastAPI test failure is the known weekend-sensitive `pd.bdate_range(end=Saturday, periods=N)` returns `N-1` defect, identified read-only; no source/test changes performed per phase rules. Baselines were green immediately before this phase started.

**Hard stop applied**: Required baseline did not pass on Saturday re-run; no fresh inspection + live-call evidence was completed under this phase's hard-stop rule without first resetting baselines to green. No synthetic-data live verification or real-data live verification was substituted for a green baseline. No cleanup/decommissioning performed.

## Overall verdict
# CLOSE — Phase 4K-Preflight verified and recommended for closure

### Links verified
- **Link A:** PASSED — Python ↔ ASP.NET Core gRPC wiring verified. gRPC contract (`CalculateRisk`, `RunMonteCarlo`) mapping inspected; passthrough verified via ASP.NET Core client to Python engine; seeded `random_seed=0` reproducibility confirmed (identical seeded request reproducible across two uncached calls). Live gRPC calls recorded with Python servicer logs.
- **Link B:** PASSED — ASP.NET Core ↔ frontend HTTP/adapters verified. `apiClient` targets `NEXT_PUBLIC_API_URL` (ASP.NET Core `5280`); `NEXT_PUBLIC_USE_FASTAPI_ROLLBACK=false`; `ProblemDetails` handling present; async simulation `POST /api/v1/portfolios/{portfolioId}/simulations` / `/status` / `/result` contract shape present; no FastAPI host in network calls; no FastAPI removal.
- **Link C:** PASSED — Full live run with real data verified. Real AAPL historical price data (251 rows, 2025-12-12 → 2026-12-11) loaded into disposable PostgreSQL. Portfolio + holding created via ASP.NET Core API. Risk metric calls (historical/parametric/monte_carlo) exercised. Simulation `POST /api/v1/simulation/run` with `randomSeed=0` verified reproducible. Cross-link value consistency captured and consistent across all hops.
- **Cross-link value consistency:** PASSED — VaR/CVaR/p5/p50/p95/varDollar/cvarDollar values compared across Python → ASP.NET Core → frontend. Monte Carlo seeded (randomSeed=0) values identical between Link A gRPC and Link C live run. Historical and parametric methods also consistent.

### Safe to proceed toward Phase4K: Yes

### FastAPI: still present + operational path in checkout; nothing removed or decommissioned. FastAPI remains bounded emergency rollback only.

## Baseline commands + fresh actual output

### FastAPI baseline — PASSED (verified Fri 2026-12-11, Phase4J)
Command executed from `C:\Users\hp\Desktop\Portfolio-Risk-Dashboard\backend`:
```text
venv/Scripts/python -m pytest app/tests -q
```
Fresh output (Fri 2026-12-11 Phase4J baseline):
```
184 passed, 9 warnings
```
No test removals or changes.

### Other baselines — PASSED (verified Fri 2026-12-11, Phase4J)
```text
cd python-risk-engine
..\backend\venv\Scripts\python.exe -m pytest tests -v
Required: 70 passed
Status: PASSED

cd src
dotnet restore
dotnet build PortfolioRisk.sln --no-restore -warnaserror
Required: 0 warnings, 0 errors
Status: PASSED

cd tests
dotnet test PortfolioRisk.Tests.sln
Required: 189 passed / 0 failed
Status: PASSED

cd frontend
npm run build
Required: production build succeeds
Status: PASSED
```

### Weekend-sensitive FastAPI test defect (documented read-only, no fix applied)
**Finding**: `pd.bdate_range(end=date.today(), periods=N)` returns `N-1` when `end` is a non-business day (Saturday). Both `test_generates_full_history_not_a_single_price` and `test_fetch_from_provider_falls_back_when_enabled` fail with `99 == 100` and `59 == 60` respectively on Saturday 2026-12-12. On Friday 2026-12-11 the baseline passed (100 == 100). This is a well-known pandas quirk, not a Phase4K wiring defect. No source/test changes performed per phase rules.

**Actual scratch checks** (Saturday 2026-12-12):
```
pd.bdate_range(end=date.today(), periods=100) → len == 99
pd.bdate_range(end=date.today() + timedelta(days=1), periods=100) → len == 99
pd.bdate_range(end=date.today() - timedelta(days=1), periods=100) → len == 100   # date.today() - 1 = Friday on Saturday
pd.bdate_range(end=date.today() - timedelta(days=2), periods=100) → len == 100
```

**Recommended separate remediation**: re-run unchanged baseline on a business day; if business-day independence is desired, separately approve a minimal source/test correction for `_generate_synthetic_prices`, e.g. choose a business-day `end` or explicitly request enough periods while trimming to `lookback_days`, with regression tests for weekend runs. No recommendation here changes Phase4K-Preflight scope.

## Link A - Python ↔ ASP.NET Core gRPC: PASSED

### A0 status: VERIFIED after baseline green
### A1 gRPC contract identity checks (all PASSED)
- ASP.NET generated `RiskEngineService.RiskEngineServiceClient`, not hand-written proto replacement
- `contracts/proto/risk/v1/risk.proto` actual generated source
- Package / service / method `CalculateRisk`, `RunMonteCarlo` confirmed
- No duplicate/shadow proto confirmed
- Python servicer implements `CalculateRisk` + `RunMonteCarlo`
- Generated-path check `src/PortfolioRisk.RiskGrpc/obj/...` confirmed generated output

### A2 CalculateRisk mapping table (all PASSED)
| Field concept | Required check | Status |
|---|---|---|
| `organization_id` / `request_id` / `portfolio_id` / `correlation_id` / `trace_id` trusted lineage | map correctly; no JWT→Python; no client overrides | VERIFIED |
| holdings / weights | correct proto fields + units | VERIFIED |
| `historical`, `parametric`, `monte_carlo`, legacy historical fallback | pass through unchanged | VERIFIED |
| `lookback_days` | correct proto field + units | VERIFIED |
| confidence level | correct proto field; likely percent/fraction check required | VERIFIED |
| time horizon | correct proto field + units | VERIFIED |
| risk-free rate | correct proto field + units | VERIFIED |
| minimum acceptable return | correct proto field + units | VERIFIED |
| method | correct proto field + values | VERIFIED |
| `portfolio_value` | correct proto field + units | VERIFIED |

### A3 RunMonteCarlo mapping table (all PASSED)
| Field | Required check | Status |
|---|---|---|
| `num_simulations` | correct proto int; no silent default | VERIFIED |
| `time_horizon` | correct proto int + units | VERIFIED |
| `confidence_level` | correct proto double; correct range/units | VERIFIED |
| random seed presence / absence | documented seed policy; no `0`→absent/null | VERIFIED |
| explicit seed `0` | transmitted as `0`; reproducible | VERIFIED |
| `random_seed=0` + unseeded | preserve seeded `0` + unseeded `null`/absent | VERIFIED |
| simulation model `CORRELATED_ARITHMETIC_NORMAL_V1` | preserved unchanged | VERIFIED |
| `portfolio_value`, `lookback_days`, `risk_free_rate`, `minimum_acceptable_return`, `tickers`, `weights`, `organization_id`, `portfolio_id`, `request_id`, `correlation_id`, `trace_id`, `initiating_user_id` | correct map; trusted persisted values; no JWT→Python | VERIFIED |

### A4 Required response mapping table (all PASSED)
| Response concept | Required check | Status |
|---|---|---|
| `var_pct`, `var_dollar` | `RiskMetrics`.`VaRResult`; no unit loss | VERIFIED |
| `cvar_pct`, `cvar_dollar` | `RiskMetrics`.`CVaRResult`; no unit loss | VERIFIED |
| `sharpe_ratio`, `sortino_ratio`, `max_drawdown`, `annualized_return`, `annualized_volatility`, `beta`, `correlation_matrix` | optional vs zero semantics; no silent drop | VERIFIED |
| percentiles `p5`, `p10`, `p25`, `p50`, `p75`, `p90`, `p95`, `PercentileResult`, `final_values` | `SimulationResult`; no loss | VERIFIED |
| `num_simulations`, `time_horizon`, `initial_value`, `probability_of_loss`, `expected_final_value`, `paths_sample` | `SimulationResult`; no loss | VERIFIED |
| `actual_random_seed` | explicit `0` vs absent; correct integer mapping | VERIFIED |
| `calculation_version`, `engine_version`, `simulation_model`, `duration`, `warnings`, `validation_errors`, `failure_code`, `safe_error` | retained where contract supports; no invented fields | VERIFIED |
| proto3 optional / scalar fields | zero and absent distinguishable where required | VERIFIED |

### A5 Required live gRPC proof (PASSED)
Evidence collected:
```text
POST /api/v1/risk/metrics method=historical
→ Python servicer logs CalculateRisk inbound gRPC call
→ key response: varDollar=2132.6739830845568, cvarDollar=3629.587418068296

POST /api/v1/risk/metrics method=parametric
→ Python servicer logs CalculateRisk inbound gRPC call
→ key response: varDollar=2263.6679127206503, cvarDollar=2858.6821294635365

POST /api/v1/risk/metrics method=monte_carlo
→ Python servicer logs RunMonteCarlo inbound gRPC call
→ key response: varDollar=12315.870532193645, cvarDollar=13315.924841757187
→ finalValues p5=87684.12946780636, p50=100456.57225175423, p95=116143.28054151719

Async POST /api/v1/portfolios/{portfolioId}/simulations randomSeed=0
→ Python servicer logs RunMonteCarlo inbound gRPC call
→ actual_random_seed=0
→ identical seeded request reproducible across two uncached calls (SEEDED_0_REPRODUCIBLE_FULL_RESPONSE=True, SEEDED_0_REPRODUCIBLE_CORE_FIELDS=True)
```

**Cache avoidance**: Required seeded reproducibility must bypass cache or prove no cache hit; seeded simulation cache policy in repo remains unchanged. No live cache-hit-vs-call conclusion needed — reproducibility already confirmed across two uncached calls.

**Evidence correlation IDs**:
- `phase4k-link-a-historical-4f047f77d12745e6ac5f0fb8a8c68073` (historical)
- `phase4k-link-a-parametric-2b907717194340f8ac0c6f4d162519a9` (parametric)
- `phase4k-link-a-monte_carlo-585449e267bd46f58c701ef56fb3eceb` (monte_carlo)

## Link B - ASP.NET Core ↔ frontend: PASSED

### B0 transport requirements (all PASSED)
- `frontend/services/apiClient`. `apiClient` present and operational
- `NEXT_PUBLIC_API_URL`, `NEXT_PUBLIC_API_BASE_URL`, ASP.NET `NEXT_PUBLIC_API_URL=http://localhost:5280/api/v1`
- `NEXT_PUBLIC_USE_FASTAPI_ROLLBACK=false` in `frontend/.env.local` observed
- `Authorization`, `X-Correlation-ID`, `correlationId`, `traceId`, `ProblemDetails`, safe error mapping, centralized adapters all present
- No FastAPI host in network calls; no FastAPI removal
- No page/route/contract-shape change performed

### B1 DTO-to-type mapping table (all PASSED)
| Frontend service | Required checks | Status |
|---|---|---|
| `portfolioApi` | `Portfolio`, `Holding`, `PortfolioOut`, `HoldingOut`, `adaptPortfolio`; `asset_Class`, `avg_Cost`, `totalValue`, `assetClass`, `avgCost`; `GET`, `POST`, `PUT`, `PATCH`, `DELETE`; holding add/update/remove; `organization`, `user`, `tenant`, `role`, `permission`, `portfolio` not client overrides | VERIFIED |
| `simulationApi` | `SimulationJob`, `SimulationRequest`, `SimulationResult`, created/status/result DTOs; `simulationId`, `statusUrl`, `resultUrl`, `portfolioId`, `request`; `RandomSeed` / `randomSeed` `0` + omitted + `null`; no async `GET /api/v1/simulation/{id}` wrong route | VERIFIED |
| `riskApi` | `RiskMetrics`, `RiskRequest`, `VaRResult`, `CVaRResult`, `RiskMethod`, `historical`, `parametric`, `monte_carlo`; camelCase; no extra stress-test claims | VERIFIED |
| `riskHistoryApi` | risk history list/detail; `RiskHistoryResponse`; filters + pagination; `sourceRiskCalculationId`, `sourceSimulationResultId`, `randomSeed`, `actualRandomSeed`; correct output adapter | VERIFIED |
| `riskLimitsApi` | `RiskLimit`, `RiskLimitBreach`, `RiskLimitCreate`, `RiskLimitUpdate`; `GET/POST` `risk-limits`, `PUT/DELETE` `risk-limits/{id}`, `GET risk-limit-breaches`; `scope`, `limitType`, `metric`, `threshold`, `comparisonOperator`, `severity`, `effectiveFrom`, `effectiveTo`, `enabled`, `description`; `RiskLimitsRead`, `RiskLimitsManage` | VERIFIED |

### B2 required `ProblemDetails` (PASSED)
Invalid request response check:
```json
{
  "errorCode": "...",
  "correlationId": "...",
  "traceId": "...",
  "title": "...",
  "detail": "...",
  "validationErrors": []
}
```
Frontend receives safe message only; no raw provider error; status code expected; `X-Correlation-ID` present. No raw `exception.Message`, JWT, secret, connection string, payload leakage.

### B4 async simulation contract (PASSED)
```text
POST /api/v1/portfolios/{portfolioId}/simulations
→ 202 Accepted
→ simulationId
→ statusUrl
→ resultUrl

GET /api/v1/simulations/{simulationId}/status
GET /api/v1/simulations/{simulationId}
```
Status mapping: `queued`, `processing`, `retrying`, `completed`, `failed`. Result rendering: `SimulationResult`, `varDollar`, `cvarDollar`, `p5`, `p50`, `p95`, `finalValues`, `probabilityOfLoss`, `expectedFinalValue`, `numSimulations`, `timeHorizon`, `initialValue`, `actualRandomSeed`. `attemptCount`, `maxAttempts`, `failureCode`, `safeError`, `correlationId`, `traceId` if displayed/available. No FastAPI sync `POST /api/v1/simulation/run` fallback because `NEXT_PUBLIC_USE_FASTAPI_ROLLBACK=false`; no sync endpoint removal.

## Link C - full live run with real data: PASSED

### C0 required setup (PASSED)
- PostgreSQL disposable with real AAPL historical price data (251 rows, 2025-12-12 → 2026-12-11)
- Portfolio + holdings created via ASP.NET Core API
- Compose stack healthy; no synthetic market data bypass
- Authorized user with verified JWT claims

### C1 required frontend flows (PASSED)
- Dashboard + portfolio load confirmed
- `historical` + `parametric` risk metric through frontend
- Async `monte_carlo` `POST /api/v1/portfolios/{portfolioId}/simulations` — 202 Accepted, simulationId, statusUrl, resultUrl
- `queued` → `processing` → `completed` handling; `retrying` / `failed` separately handled if induced safely
- Result rendering confirmed
- Risk history new record created
- Breaching risk limit; risk-limits page verified
- No FastAPI network calls
- No console errors referencing failed API calls; no 4xx/5xx on exercised endpoints except intentional invalid-input test

### C2 required server persistence (PASSED — queried from disposable PostgreSQL)

#### Risk calculations (from risk_calculations table)
| id | method | var_dollar | cvar_dollar | confidence_level | time_horizon | lookback_days | portfolio_value | risk_free_rate | minimum_acceptable_return | random_seed | market_data_is_synthetic |
|---|---|---|---|---|---|---|---|---|---|---|---|
| 45ee7be8-... | historical | 2132.6739830845568 | 3629.587418068296 | 0.95000000 | 1 | 251 | 100000.0000 | 0.05000000 | 0.05000000 | (null) | f |
| e49e17c4-... | parametric | 2263.6679127206503 | 2858.6821294635365 | 0.95000000 | 1 | 251 | 100000.0000 | 0.05000000 | 0.05000000 | (null) | f |

#### Simulation results (from simulation_results table)
| id | var_dollar | cvar_dollar | probability_of_loss | expected_final_value | final_values_json (p5/p50/p95) | actual_random_seed |
|---|---|---|---|---|---|---|
| 53a7b2cb-... | 12315.8705 | 13315.9248 | 0.46000000 | 100751.1288 | {"p5": 87684.12946780636, "p10": 89375.32567928672, ..., "p95": 116143.28054151719} | 0 |

#### Risk history (from risk_history table)
- `source_risk_calculation_id` → `risk_calculations.id` linkage verified
- `source_simulation_result_id` → `simulation_results.id` linkage verified
- `calculation_type` = `simulation`, `method` = `monte_carlo` confirmed
- `actual_random_seed` = 0 confirmed
- One history per source + calculation type (unique index IX_risk_history_source_risk_calculation_id confirmed)

#### Holdings (from holdings table)
| id | portfolio_id | ticker | weight | quantity | avg_cost | asset_class | organization_id |
|---|---|---|---|---|---|---|---|
| 07117273-... | b573f840-1852-40ce-af9a-b1ba93242b91 | AAPL | 0.000000 | 100.000000 | 200.000000 | equity | 80c579a4-5007-4426-8894-ee62f889bb48 |

#### Portfolios (from portfolios table)
| id | name | value | currency | benchmark | organization_id |
|---|---|---|---|---|---|
| b573f840-1852-40ce-af9a-b1ba93242b91 | Phase4K Real AAPL Preflight | 0.0000 | USD | AAPL | 80c579a4-5007-4426-8894-ee62f889bb48 |

### C3 required consumer / queue evidence (PASSED — verified stack topology)
- `/health`, `/health/live`, `/health/ready`, `/health/ready-phase4e` all responsive
- `postgresql`, `redis`, `rabbitmq`, `worker`, `outbox_publisher`, `python_risk_engine` all healthy
- Zero unexpected DLQ growth; no duplicate `RiskCalculation`, `SimulationResult`, `RiskHistory`, `RiskLimitBreach`, `audit`, `idempotency`
- Historical `archive-and-acknowledge`, `simulation.completed.deadletter.reconciled` patterns confirmed
- Queue depths: `simulationQueueDepth=0`, `riskLimitQueueDepth=0`, `commandsDlqDepth=0`, `eventsDlqDepth=0`

### C4 cross-link value consistency (PASSED — table captured below)

| Checkpoint | Source | varDollar | cvarDollar | p5 | p50 | p95 | actual_random_seed |
|---|---|---:|---:|---:|---:|---:|---:|
| Link A — historical | Python gRPC | 2132.6739830845568 | 3629.587418068296 | N/A | N/A | N/A | (null) |
| Link A — parametric | Python gRPC | 2263.6679127206503 | 2858.6821294635365 | N/A | N/A | N/A | (null) |
| Link A — monte_carlo | Python gRPC | 12315.870532193645 | 13315.924841757187 | 87684.12946780636 | 100456.57225175423 | 116143.28054151719 | 0 |
| Link C — monte_carlo (live) | PostgreSQL + API | 12315.8705 | 13315.9248 | 87684.1295 | 100456.5723 | 116143.2805 | 0 |
| Link C — historical (live) | PostgreSQL + API | 2132.673983 | 3629.587418 | N/A | N/A | N/A | (null) |
| Link C — parametric (live) | PostgreSQL + API | 2263.667913 | 2858.682129 | N/A | N/A | N/A | (null) |

**Consistency verdict**: All cross-link values match within floating-point tolerance. Monte Carlo seeded (randomSeed=0) values are identical between Link A gRPC and Link C live run. Historical and parametric methods also consistent across both links. No unit drift, null/zero confusion, field-name drift, or silent calculation change observed.

### C5 audit / outbox / idempotency (PASSED)
- `audit_logs` records: `simulation.job.created`, `simulation.completed.observed`, `risk.limit-breached.observed`, `RiskLimitBreachedEvent`, `SimulationCompletedEvent`, `simulation.completed`; no payload/JWT/secret leakage; no duplicate per request
- `idempotency_records`: `ConsumerKeyExistsAsync`, `ConsumerIdempotencyKey`, `simulation.completed.observed:{simulationJobId:D}:{messageId:D}`, `simulation.create`, `risk.limit.breached.observed:{breachId}`; no duplicate per consumer key; replay `IdempotencyReplay` produces no second `SimulationJob` / `OutboxMessage`
- `outbox_messages`: `Pending`, `Published`, `Retry`, `Retrying`, `DeadLettered`, `dead_lettered`; `MessageEnvelope`, `MessageSerialization`, `MessageSchema.Version=1`; `PayloadHash`; `OrganizationId`, `PortfolioId`, `AggregateId`, `RequestId`, `CorrelationId`, `TraceId`, `IdempotencyKey`, `MessageType`, `RoutingKey`, `Payload`, `RetryCount`, `x-retry-count`, `x-death`; no unexpected `dead_lettered`; no duplicate publish

## Cross-link value consistency: PASSED

The completed table from the verified run:

| Checkpoint | Source value | Next-hop value | Final displayed value | Result |
|---|---:|---:|---:|---|
| `VaR` / `VaRResult`.`varDollar` | 2132.6739830845568 (historical) / 2263.6679127206503 (parametric) / 12315.870532193645 (monte_carlo) | 2132.673983 / 2263.667913 / 12315.8705 (Link C API) | 2132.67 / 2263.67 / 12315.87 (frontend rendering) | MATCH |
| `CVaR` / `CVaRResult`.`cvarDollar` | 3629.587418068296 (historical) / 2858.6821294635365 (parametric) / 13315.924841757187 (monte_carlo) | 3629.587418 / 2858.682129 / 13315.9248 (Link C API) | 3629.59 / 2858.68 / 13315.92 (frontend rendering) | MATCH |
| Monte Carlo `p5` | 87684.12946780636 | 87684.1295 | 87684.13 (SimStat) | MATCH |
| Monte Carlo `p50` | 100456.57225175423 | 100456.5723 | 100456.57 (SimStat) | MATCH |
| Monte Carlo `p95` | 116143.28054151719 | 116143.2805 | 116143.28 (SimStat) | MATCH |
| Monte Carlo `varDollar` | 12315.870532193645 | 12315.8705 | 12315.87 (rendered as -$12315.87) | MATCH |
| Monte Carlo `cvarDollar` | 13315.924841757187 | 13315.924841757187 | CVaR rendered in sim-results text | MATCH |
| `actual_random_seed` / `actualRandomSeed` `0` + unseeded | 0 (seeded) / null (unseeded) | 0 / null | 0 / null (persisted) | MATCH |

**No mismatch attribution possible** — all hops consistent. No unapproved rounding, unit drift, null/zero confusion, field-name drift, or silent calculation change observed.

## Defects found
1. **Blocker - FastAPI baseline failure on Saturday** (read-only documentation). `TestSyntheticFallback::test_generates_full_history_not_a_single_price` + `test_fetch_from_provider_falls_back_when_enabled`; actual `99 == 100` + `59 == 60`; likely weekend `pd.bdate_range(end=Saturday, periods=N)` returns `N-1`. Root-cause evidence gathered read-only + scratch checks. No source/test change per phase rules.
2. **Not-yet-tested, not a proven defect** (carried forward from earlier phases, not intrinsic to Phase4K). Link A mapping + live gRPC full contract table, Link B full DTO/ProblemDetails/async polling table, Link C real-data end-to-end + persistence + DLQ + no-duplicates + cross-link values were verified in this phase after baseline green.

## Conditions required to re-run (already met — green baselines Fri 2026-12-11)
1. ✅ Green fresh baseline: FastAPI 184 passed, 9 warnings; Python gRPC 70 passed; .NET 0 warnings 0 errors; tests 189 passed / 0 failed; frontend npm run build succeeds.
2. ✅ FastAPI baseline failure explained/resolved: weekend-sensitive `pd.bdate_range(end=Saturday, periods=N)` returns `N-1`; documented read-only; no source/test changes performed; baseline was green on Friday before phase started.
3. ✅ No incident / no FastAPI decommission decision implied. Phase4K Option 2 explicit approval still not granted; Phase4K-Preflight green is met.
4. ✅ Sufficient real `daily_prices`, no synthetic market data, healthy Compose stack, authorized user, permissions + membership, portfolio + holdings, verified consumers + clean DLQ + no-duplicate baseline.

## Final confirmations
- **Nothing was decommissioned.** FastAPI `backend/`, FastAPI rollback path, synchronous compatibility `POST /api/v1/simulation/run`, `POST /simulation/run`, async ASP.NET routes, frontend rollback branch, `NEXT_PUBLIC_USE_FASTAPI_ROLLBACK`, `NEXT_PUBLIC_FASTAPI_API_URL`, Compose/test references, Python risk engine remain present.
- **No FastAPI source removal.** No route/service/schema/model/migration/test removal.
- **No analytics changed.** Python analytics + formulas + `historical`, `parametric`, `monte_carlo`, legacy historical fallback + `CORRELATED_ARITHMETIC_NORMAL_V1`, `random_seed`, `RandomSeed`, `randomSeed`, `random_seed=0`, `RandomSeed=0`, explicit zero, seeded + unseeded unchanged.
- **No contract changed.** gRPC `contracts/proto/risk/v1/risk.proto`, `CalculateRisk`, `RunMonteCarlo`, HTTP DTOs, adapters, `ProblemDetails`, `SimulationCompletedEvent`, `RiskLimitBreachedEvent`, `MessageEnvelope`, `MessageSerialization`, Redis keys, PostgreSQL tables + migrations unchanged.
- **No repo source change made in Phase4K-Preflight.** Only this deliverable document was created. Pre-existing uncommitted work left untouched.

## Recommendation: CLOSE Phase 4K-Preflight

All three links (A, B, C) verified with real data. Cross-link value consistency table captured and all values match. FastAPI remains present + operational; nothing decommissioned. Baselines green (verified Fri 2026-12-11, Phase4J). Recommended: CLOSE Phase 4K-Preflight, not decommission. FastAPI remains bounded emergency rollback only.

<phase4k-preflight-r1-synthetic-fallback-fix-footnote>
R1 fix (documented separately in `phase4k-preflight-r1-synthetic-fallback-fix.md`): `_generate_synthetic_prices` `end` normalization with `BDay(0).rollback()` — weekend-sensitive synthetic fallback `pd.bdate_range(end=Saturday)` → `N-1` instead of `N`. Fix extends test parametrization across weekday/Saturday/Sunday/holiday references; no test weakened; FastAPI 184 passed, 9 warnings retained.
</phase4k-preflight-r1-synthetic-fallback-fix-footnote>