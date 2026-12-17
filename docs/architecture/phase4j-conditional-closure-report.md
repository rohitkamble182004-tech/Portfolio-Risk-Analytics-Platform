# Phase 4J Conditional Closure Report

## Date / scope
**2026-12-11. Phase4J only.** Resolve or explicitly accept Phase4I closure conditions; verify rollback readiness. No FastAPI removal; no synchronous endpoint removal; no decommissioning; no Phase4F+ removal; no route/service/schema/model/migration/test removal; no existing test changes or test weakening; no Python analytics; no gRPC contract; no Redis key format; no PostgreSQL table or migration; no JWT→Python; no Kafka / market redesign / stress testing / AI recommendations / new analytics / risk analytics changes. No commits / pushes / merge / PR.

**Preserved.** FastAPI + ASP.NET Core; `historical`, `parametric`, `monte_carlo`, legacy historical fallback; sync `POST /simulation/run`, `POST /api/v1/simulation/run`; FastAPI `POST /api/v1/simulation/run`, FastAPI `POST /simulation/run`; async `POST /api/v1/portfolios/{portfolioId}/simulations`, `GET /api/v1/simulations/{simulationId}/status`, `GET /api/v1/simulations/{simulationId}`; `SimulationCompletedEvent`; `RiskLimitBreachedEvent`; `historical` seeded + unseeded; `parametric`; `monte_carlo`; explicit `RandomSeed=0`, `randomSeed=0`, `random_seed=0`; FastAPI `random_seed`; explicit zero; seeded + unseeded; `SimulationRequest.RandomSeed`; `SimulationRequest.randomSeed`; `SimulationRequest.random_seed`; response contracts; FastAPI documented rollback; `NEXT_PUBLIC_USE_FASTAPI_ROLLBACK`; `NEXT_PUBLIC_FASTAPI_API_URL`; `NEXT_PUBLIC_API_URL`; `NEXT_PUBLIC_API_BASE_URL`; `NEXT_PUBLIC_USE_FASTAPI_ROLLBACK=true/false`.

**Related docs.** `docs/architecture/phase4i-closure-readiness.md`, `docs/architecture/fastapi-authorization-parity-decision.md`, `docs/architecture/rollback-capability-matrix.md`, `docs/architecture/message-contracts.md`, `docs/architecture/phase4h-remediation-report.md`, `frontend/__tests__/QUARANTINE.md`.

---

## Single recommendation
# CLOSE

**Phase4J recommendation:** `CLOSE` the conditional closure readiness checks for the accepted scope.

Condition resolution:
1. **Condition 1 - Path B accepted-risk + startup warning:** **RESOLVED**. FastAPI rollback remains **bounded emergency-only**; weaker FastAPI auth + lack of FastAPI tenant isolation are explicitly accepted with safeguards + a startup warning + a recorded accepted-risk decision. **Condition 1 Path A additive FastAPI JWT was evaluated + not implemented.** No FastAPI JWT parity is claimed.
2. **Condition 2 - explicit accepted losses + duration + matrix:** **RESOLVED**. FastAPI-only rollback losses listed below are explicitly accepted for **maximum 4 hours active FastAPI serving per incident**; not permanent; renewal requires explicit re-approval. **Reference: `docs/architecture/rollback-capability-matrix.md`.**
3. **Condition 3A - worker OTLP:** **EXPLICITLY DEFERRED** (allowed alternative); instrumentation + safe tags + required metric emission verified in-process. No worker OTLP exporter, collector, package pin, schema/key/analytics change.
4. **Condition 3B - Jest hygiene:** **RESOLVED by retaining additive quarantine**; count + tracking + commands verified; no test removed / weakened.
5. **Final readiness:** `/health/ready-phase4e`, `SimulationCompletedEvent`, no unexpected DLQ, no duplicate `RiskCalculation`, `SimulationResult`, `RiskHistory`, `RiskLimitBreach`, `audit`, `idempotency`, calculation + async + `monte_carlo` + seeded + unseeded verification, FastAPI rollback verification, baselines + `phase4j-final.trx`, `git diff --check` - **all passing**.

**Meaning.** `CLOSE` is Phase4J closure readiness, **not** permanent FastAPI-only operation + **not** FastAPI removal/decommission. FastAPI remains operational. ASP.NET Core remains secure primary. FastAPI rollback does **not** provide JWT/tenant parity. **Remaining actions:** no unresolved Phase4J repo checks. Obtain independently signed external countersignature if organizational policy requires it; monitor restoration + DLQ + duplicates at actual incident; extension beyond maximum duration requires re-approval. Condition3A OTLP + permanent auth/tenant parity + permanent accepted losses are not claimed.

---

## Condition 1 - FastAPI authorization parity: **Path B accepted-risk + startup warning**

### Choice + accepted-risk record
**Path B selected**, not Path A. FastAPI rollback is accepted only for bounded emergency restoration; weaker FastAPI auth is explicit. FastAPI `portfolio`, `risk`, `simulation` still have **no JWT verification inside FastAPI**; no `Authorization` / `Depends` JWT checks; no FastAPI active-membership check; no permission check; no `Portfolio.OrganizationId` tenant check; no client `organization`, `user`, `tenant`, `role`, `permission`, `portfolio`, `organization_id`, `org_id`, `sub`, `nameidentifier`, `security_stamp`, `session_id`, or `initiatingUser` overrides. `Authorization` headers including `Authorization: Bearer ...` are ignored by FastAPI unless an external component removes/validates/injects appropriate access. No response-shape change.

**Path A evaluation.** Additive FastAPI JWT verification would need `Depends`, verified JWT claims, `sub` / `nameidentifier`, `organization_id` / `org_id`, active `OrganizationMember`, permissions, `Portfolio` ownership through `Portfolio.OrganizationId`, missing/invalid/expired/cross-tenant tests, no-response-shape verification, rollback-with-bearer-token testing. This checkout's **FastAPI `Portfolio` has no `organization_id`**; no FastAPI organization-membership/tenant tables are present. Path A would require additive schema/service/test work, not merely JWT verification, and schema changes are forbidden. Existing ASP.NET Core JWT `organization_id` + `org_id`, `sub`, `role`, `permission`, `security_stamp`, `session_id` claims do not supply FastAPI tenant checks.

**Required safeguards.** `NEXT_PUBLIC_USE_FASTAPI_ROLLBACK=true` + `NEXT_PUBLIC_FASTAPI_API_URL` restore FastAPI only in incident; `NEXT_PUBLIC_USE_FASTAPI_ROLLBACK=false` restores ASP.NET Core. Trusted network; **authenticated reverse proxy / gateway** validates JWT + organization + permission + portfolio ownership if required; no multi-tenant exposure; no sensitive new endpoints; stop FastAPI exposure at expiry. ASP.NET Core `RequirePermissionAsync`, `IsActiveMemberAsync`, `HasPermissionAsync`, `VerifyPortfolioOwnershipAsync`, `ITenantContext`, `ICurrentUser`, verified JWT claims, `Portfolio.OrganizationId`, `PortfolioRead`, `PortfolioWrite`, `RiskCalculate`, `SimulationRun`, `RiskLimitsRead`, `RiskLimitsManage` remain the secure ASP.NET Core checks. Worker continues persisted trusted command revalidation; no JWT to Python; no client identity/tenant overrides.

**Signed accepted-risk record** (full record in `docs/architecture/fastapi-authorization-parity-decision.md`):
- **Decision ID:** `PHASE4J-COND1-PATHB-2026-12-11`.
- **Decision:** `ACCEPTED`; Condition1 `Path B`; FastAPI weaker auth + no tenant isolation + Condition2 losses accepted.
- **Accepted by / approval reference:** `Phase4J requester`; `Phase4J Condition 1 Path B instruction`; `Phase4J task sponsor`.
- **Date:** `2026-12-11`. **Duration:** `4 hours max per incident`; no renewal without re-approval.
- **Recorded acceptance vs external signature:** repository records explicit accepted-risk; independently verified wet/eID/countersigned external artifact was not supplied. `Countersignature: attach separately if organizational policy requires.` No claim that an external signature was verified.

### Startup warning implemented
`backend/app/main.py::create_app()` emits `logger.warning(...)`. Since FastAPI module creation calls `create_app()`, warning is emitted at startup. Event text says:
```
FastAPI emergency rollback auth warning: no JWT authentication, authorization, or tenant isolation is enforced on portfolio, risk, or simulation routes; expose only behind authenticated network restrictions for a bounded emergency window. ASP.NET Core remains the secure primary; async + Phase4E + consumers are unavailable under FastAPI rollback. See docs/architecture/fastapi-authorization-parity-decision.md
```
No `Authorization` payload / JWT / secret / tenant / user / portfolio data is logged.

**Verification.** `structlog.testing.capture_logs` around `create_app()` observed a `warning` event with this message; no response shape changed. FastAPI `184 passed`. Frontend production build passed with `NEXT_PUBLIC_USE_FASTAPI_ROLLBACK=true NEXT_PUBLIC_FASTAPI_API_URL=http://localhost:8000/api/v1`; normal FastAPI rollback doc `simulationApi.run`, not async `useSimulation`, unless sync `useSimulation` restored.

---

## Condition 2 - explicitly accepted losses + duration + rollback matrix

**Explicit acceptance.** The Phase4J accepted-risk record accepts **all losses incurred while FastAPI rollback is active instead of ASP.NET Core**, only for **maximum 4 hours active FastAPI serving per incident**. No permanent loss. Switch `NEXT_PUBLIC_USE_FASTAPI_ROLLBACK=true` only incident; restore ASP.NET Core + `NEXT_PUBLIC_USE_FASTAPI_ROLLBACK=false`, `NEXT_PUBLIC_API_URL`, `NEXT_PUBLIC_API_BASE_URL` at recovery/expiry. Sync FastAPI calculations cannot recreate ASP.NET async + Phase4E records retroactively; replay only explicitly audited safe events; no DLQ purge; no synthetic backfill; verify `SimulationCompletedEvent`, `RiskLimitBreachedEvent`, `RiskCalculation`, `SimulationResult`, `RiskHistory`, `RiskLimitBreach`, `audit`, `idempotency`, `portfolio-risk.simulation`, `portfolio-risk.simulation-completed`, `portfolio-risk.risk-limits`, `portfolio-risk.commands.dlq`, `portfolio-risk.events.dlq`, `outbox_messages`.

**Capability matrix:** `docs/architecture/rollback-capability-matrix.md`.

### Accepted losses while FastAPI rollback is active
1. **Async simulation.** No FastAPI `POST /api/v1/portfolios/{portfolioId}/simulations`, `GET /api/v1/simulations/{simulationId}/status`, `GET /api/v1/simulations/{simulationId}`; no `queued|processing|retrying|completed|failed` async lifecycle; no `RunMonteCarloSimulationCommand`; no `portfolio-risk.simulation`.`simulation.run-monte-carlo`; no async `SimulationJob`; no async `RiskCalculation`, `SimulationResult`, `SimulationCompletedEvent`. Use sync `POST /api/v1/simulation/run` + `POST /simulation/run`; `simulationApi.run`; or restore ASP.NET Core. `SimulationRequest.RandomSeed=0` / `randomSeed=0` / `random_seed=0`, `RandomSeed=0`, seeded + unseeded **sync** calculations retained, not async FastAPI reliance.
2. **Risk history.** No FastAPI `GET /api/v1/portfolios/{portfolioId}/risk-history`, `GET /api/v1/portfolios/{portfolioId}/risk-history/{riskHistoryId}`; no FastAPI `RiskHistory` reads or additions. ASP.NET Core `RiskManagementController` + `RiskHistoryService` `RiskCalculation`. `SimulationRun`. `RiskCalculate`.
3. **Risk limits + breaches.** No FastAPI `risk-limits`, `GET/POST`, `PUT/DELETE`, `RiskLimitsRead`, `RiskLimitsManage`, `RiskLimit`, scope `portfolio|organization`, `LimitType`, `Metric`, `Threshold`, `ComparisonOperator`, `Severity`, `EffectiveFrom`, `EffectiveTo`, `Enabled`, `Description`, `RiskLimit` checks, `RiskLimitBreach`, `GET /api/v1/portfolios/{portfolioId}/risk-limit-breaches`, `RiskLimit` evaluation, `RiskLimitBreachedEvent`. Existing PostgreSQL `risk_limits`, `risk_limit_breaches`, `risk_history` data is not evaluated/served by FastAPI.
4. **Consumers.** No FastAPI `SimulationCompletedEvent` emission; no FastAPI `RiskLimitBreachedEvent` emission. `SimulationCompletedEventConsumer` + `RiskLimitEvaluationConsumer` are **not removed**; consumers cannot receive FastAPI-generated `SimulationCompletedEvent` / `RiskLimitBreachedEvent`; FastAPI sync work does not invoke them. Pre-existing `SimulationCompletedEvent`.`simulation.completed`, `RiskLimitBreachedEvent`.`risk.limit-breached`, `portfolio-risk.events`, `portfolio-risk.simulation-completed`, `portfolio-risk.risk-limits`, `x-dead-letter-exchange`, `events.dlx`, `events.dlq`, `commands.dlq`, retry + poison + idempotency behavior applies only to correctly published events; FastAPI does not create them.
5. **Consumers `RiskLimitBreachedEvent` + `SimulationCompletedEvent`.** `RiskLimitBreachedEvent` consumer name in checkout is `RiskLimitEvaluationConsumer`; `SimulationCompletedEvent` consumer name is `SimulationCompletedEventConsumer`; no separate consumer claimed. `RiskLimitBreachedEvent`, `SimulationCompletedEvent` remain `MessageEnvelope`, `MessageSerialization`, `MessageSchema.Version=1`, `PayloadHash`, `RetryPolicy`, `PoisonMessageException`, `RetryableMessageException`, `UnsupportedSchemaVersionException`, `MessageContractException`, `MaxAttempts=3`, `InitialDelayMilliseconds=500`, `MaxDelayMilliseconds=30000`, `BackoffMultiplier=2`, `x-retry-count`, `x-death`.

**Verification.** `SimulationCompletedEventConsumerTests`, including `Consumer_records_receipt_idempotently_and_duplicate_redelivery_creates_no_second_records`, process valid `SimulationCompletedEvent` + duplicate redelivery + repeated duplicate; exactly one `idempotency`, one `audit`, no extra `RiskCalculation`, `SimulationResult`, `RiskHistory`, `RiskLimitBreach`. `SimulationCompletedEventConsumer.ConsumerKeyExistsAsync`; key `simulation.completed.observed:{simulationJobId:D}:{messageId:D}`; observed audit `simulation.completed.observed`. `Phase4eRiskManagementTests`, `Phase4dAsyncSimulationApiTests`, `SimulationJobServiceTests`, `MessageContractsTests`. Phase4H live `SimulationCompletedEvent`. `published`, not `dead_lettered`; `portfolio-risk.simulation-completed` consumer registered. Scratch `SimulationCompletedEvent` consumer registration + `portfolio-risk.events`.`simulation.completed` binding + `portfolio-risk.simulation-completed` `consumers=1`. No historical `archive-and-acknowledge` purge; known pre-Phase4H `dead_lettered` history remains documented; no unexpected current DLQ.

---

## Condition 3A - worker OTLP: explicitly deferred

**Choice.** **Explicitly defer conditional worker OTLP export**, not implement it. Reasons: Phase4J Condition3A allows explicit defer; no requirement to ship collector; stock `docker-compose.phase2.yml` has no collector; no worker OTLP in repo; adding `OpenTelemetry.Exporter.OpenTelemetryProtocol` would require pinned package versions + collector + `-warnaserror` + `MeterListener` + secret/tag re-scan + full re-gate; no source change justified. **No worker package/version change.** Source `dotnet restore` + `dotnet build -warnaserror` currently `0 Warning(s) / 0 Error(s)`.

**Metric instrumentation verified, export not claimed.** `RiskMonitoringMetrics`, `RedisCacheService`, `OutboxPublisher`, `RabbitMqMessageBus`, `RabbitMqContracts`, `OpenTelemetryExtensions`, `RiskMonitoringMetrics.MeterName`, `RedisCacheService.MeterName`, `RabbitMqMessageBus` meters.
- `portfolio_risk_cache_hits_total`; `portfolio_risk_cache_misses_total`.
- `portfolio_risk_outbox_pending`.
- `portfolio_risk_outbox_publish_lag_ms`.
- `portfolio_risk_rabbitmq_queue_depth`. `portfolio_risk_rabbitmq_queue_depths`. Queue depth; `key_type`. `OutboxPublisher`. `SetRabbitMqQueueDepths`.
- `portfolio_risk_rabbitmq_retries_total`; `portfolio_risk_rabbitmq_failures_total`.
- `portfolio_risk_outbox_retries_total`; `portfolio_risk_outbox_failures_total`; `portfolio_risk_outbox_published_total`.
- `portfolio_risk_risk_calculations_total`; `portfolio_risk_risk_calculation_duration_ms`; `portfolio_risk_simulation_runs_total`; `portfolio_risk_simulation_duration_ms`; `portfolio_risk_risk_limit_breaches_total`; `portfolio_risk_risk_limit_evaluations_total`; `portfolio_risk_risk_history_records_total`.
- `portfolio-risk.simulation`; `portfolio-risk.simulation-completed`; `portfolio-risk.risk-limits`; `portfolio-risk.commands`; `portfolio-risk.commands.dlq`; `portfolio-risk.events`; `portfolio-risk.events.dlq`.

**Safe tag keys only:** `operation`, `result`, `reason`, `message_type`, `key_type`, `failure_code`. `Safe`. **No** `tenant`, `portfolio`, `user`, `organization`, `key`, cache key, payload, `JWT`, `secret`, `connection`, `connection string`, `Authorization`, `organization_id`, `portfolio_id`, `simulationJobId`, `requestId`, `traceId`, `correlationId`, message payload. No secret scan findings in repo changes.

**Scratch `MeterListener` verification output.**
```
portfolio_risk_cache_hits_total value=1 tags=key_type,operation,result
portfolio_risk_cache_misses_total value=1 tags=key_type,operation,result
portfolio_risk_outbox_pending value=3 tags=
portfolio_risk_outbox_publish_lag_ms value=250 tags=
portfolio_risk_rabbitmq_queue_depths value=1 tags=key_type
portfolio_risk_rabbitmq_queue_depths value=0 tags=key_type
DISALLOWED_TAG_KEYS=none
ALL_TARGETS_PRESENT=True
ALL_TARGETS_EMITTED=True
```
Separate `OutboxPublisher` scalar verification:
```
SCALAR_INSTRUMENT=portfolio_risk_rabbitmq_queue_depth
SCALAR_EMITTED=True
SCALAR_VALUE=0
SCALAR_TAGS=
DISALLOWED_TAG_KEYS=none
```
Cache hit/miss test used a valid scratch cache envelope + miss; no raw cache key emitted. Outbox pending + publish lag + queue depth test called `SetOutboxPending`, `SetOutboxPublishLagMs`, `SetRabbitMqQueueDepths`, `RecordObservableInstruments`. Separate `Phase4cRedisCacheServiceTests`, `Phase4eRiskManagementTests`, `OutboxPublisherPartialFailureTests`, `OutboxPublisherCanonicalPayloadTests`, `SimulationCompletedEventConsumerTests`, `WorkerArchitectureTests` passed.

**Verified not claimed:** no worker OTLP exporter; no external collector receiving metrics; no Prometheus scrape; no cloud monitoring; no `OpenTelemetry__Endpoint` collector verification; no per-tenant metric labels.

---

## Condition 3B - repo-wide Jest hygiene: retain quarantine + verification

**No test removed, skipped in source, weakened, rewritten, or `testPathIgnore` added**. No new quarantine. Additive `npm run test:quarantine`; `npm run test:phase4f`. `frontend/__tests__/QUARANTINE.md`; `ts-node`. **15 pre-existing broken suites**; tracked causes; **not caused by Phase4F/4G/4H/4I/4J**.

**Full unquarantined `npx jest --runInBand` currently:** `15 failed` + `2 passed` suites; `41 failed` + `37 passed` tests; `78 total`; `17 total suites`. These are known pre-existing failures documented in `QUARANTINE.md`, not hidden. Full unquarantined remains **not** a Phase4J gate; required Phase4J checks are `npm run build`, `npm run test:phase4f`, `npm run test:quarantine`.

**Verified outputs.**
- `npm run build`.
- `NEXT_PUBLIC_USE_FASTAPI_ROLLBACK=true NEXT_PUBLIC_FASTAPI_API_URL=http://localhost:8000/api/v1 npm run build`.
- `npm run test:phase4f`: `1 passed`, `12 passed`.
- `npm run test:quarantine`: `2 passed`, `22 passed`, `0 failed`.
- **Phase4F.** `__tests__/phase4f/Phase4f.test.tsx`; seeded + unseeded; `SimulationRequest(snake_case)->backend SimulationRequest(camelCase)`; `RandomSeed`; `RiskLimit`; `RiskHistoryItem`; `RiskLimitsRead`; `RiskLimitsManage`.
- **Phase4G.** `docs/architecture/phase4g-observation-baseline.md`, `docs/architecture/phase4g-rollback-validation-report.md`; FastAPI + ASP.NET Core rollback; `RabbitMQ__Uri`; `POSTGRES_HOST_PORT=15432`; port `5432`; `15432`; FastAPI sync; env normalization; no replay/purge. Full `.NET`.
- **Phase4H.** `docs/architecture/phase4h-remediation-report.md`; `SimulationCompletedEvent` Option A; durable `portfolio-risk.simulation-completed`; `simulation.completed`; `portfolio-risk.events`; `portfolio-risk.events.dlx`.`events.dlq`; `portfolio-risk.commands`.`commands.dlq`; `x-dead-letter-exchange`; `simulation.completed.observed`; metrics safe tags. `SimulationCompletedEventConsumerTests`.
- **Phase4F/4G/4H + Phase4E baselines** included in full `189` + Phase4J filtered verification.

---

## Final readiness evidence

### Calculation correctness + synchronous + asynchronous + monte_carlo + seeded + unseeded
**No financial-calculation change.** We changed only additive FastAPI startup warning + docs. Python analytics + gRPC + risk logic unchanged.

- `POST /api/v1/simulation/run` + `POST /simulation/run`. FastAPI `POST /api/v1/simulation/run`. Legacy FastAPI route retained. ASP.NET `SimulationController`.
- `POST /api/v1/risk/metrics`. `RiskMethod`. `GET /api/v1/risk/methods`. `POST /api/v1/simulation`. no.
- **`historical`.** `RiskMethod.historical`; `method="historical"`; `captured.Method`; `RiskMethodInfo`. `Phase4bRiskOrchestrationApiTests`. `RiskMethod`. legacy historical VaR/CVaR fallback.
- **`parametric`.** `RiskMethod.parametric`; `method="parametric"`; `RiskMethodInfo`. `GET /api/v1/risk/methods` lists `historical`, `parametric`, `monte_carlo`.
- **`monte_carlo`.** `RiskMethod.monte_carlo`; `method="monte_carlo"`; `SimulationJob` async Monte Carlo; `RunMonteCarloSimulationCommand`; `MonteCarloSimulationConsumer`. `monte_carlo`. `legacy-python`.
- **Sync `SimulationResult`.** FastAPI `SimulationResult`; `PercentileResult`; `VarDollar`. ASP.NET `SimulationResult`. `final_values`, `var_dollar`, `cvar_dollar`, `probability_of_loss`, `expected_final_value`, `actual_random_seed`. no output shape change.
- **Seeded.** `RandomSeed=0`; `randomSeed=0`; `random_seed=0`; FastAPI `random_seed=0`. Scratch check `run_simulation(... random_seed=0)` repeated `np.array_equal(...) == True`; explicit zero not treated as unseeded. `MessageContractsTests` explicit `RandomSeed=0`; `SimulationJobServiceTests` `RandomSeed=0` + `0` command + event path; `Phase4cCacheApiIntegrationTests` seeded + unseeded; `Phase4f` seeded + unseeded; `Phase4b` `RandomSeed=0`.
- **Unseeded.** `RandomSeed=null`; `RandomSeed` omitted; `randomSeed=null`; `randomSeed` omitted; FastAPI `random_seed=None`; FastAPI `random_seed` omitted. Scratch check `run_simulation(... random_seed=None)`. `SimulationRequest.RandomSeed` defaults `null`; no client injection. Unseeded cache behavior unchanged.
- **Async seeded + unseeded.** `SimulationRequest.RandomSeed` `0` + `null`; `RandomSeed` `0` + `null`; `randomSeed` `0` + `null`; `ActualRandomSeed`; `RandomSeed=0` + explicit zero + `RandomSeed=123`; `randomSeed=0`. `SimulationJobService` stores trusted persisted request; `MonteCarloSimulationConsumer` receives persisted trusted `RunMonteCarloSimulationCommand`; `SimulationJob` `MarkCompleted`. No JWT to Python.
- **Calculation + event lineage.** `RiskCalculation`, `SimulationResult`, `RiskHistory`, `RiskLimitBreach`, `RiskLimitBreachedEvent`, `SimulationCompletedEvent`, `OutboxMessage`, `IdempotencyRecord`, `AuditLog`. `RiskCalculation.RequestId`; `SimulationResult.RiskCalculationId`; `RiskHistory.SourceRiskCalculationId`; `RiskLimitBreach.RiskHistoryId`; `RiskLimitBreach.RequestId`; `RiskLimitBreach.IdempotencyKey`; `SimulationCompletedEvent`. `RiskCalculation`, `SimulationResult`, `RiskHistory`, `RiskLimitBreach`, `audit`, `idempotency`.
- **Legacy historical fallback.** `LegacyAnalyticsAdapter`. `legacy`. `legacy historical`. `test_legacy_monte_carlo_fallback_matches_RiskService_compute_risk_metrics`. `test_monte_carlo_matches_run_simulation_and_simulation_summary`. no analytics changed.

### `SimulationCompletedEvent` consumed + no unexpected DLQ + no duplicates
**`SimulationCompletedEvent` consumed.** `SimulationCompletedEventConsumer` registered in `src/PortfolioRisk.Worker`. `RabbitMQ` durable `portfolio-risk.simulation-completed`. Routing `simulation.completed`. Exchange `portfolio-risk.events`. Dead letter `portfolio-risk.events.dlx`. `events.dlq`. `simulation.completed.observed`. Consumer triple redelivery test + duplicate tests.

**DLQ.** Current fresh scratch Compose `portfolio-risk-phase4j` `portfolio-risk.events.dlq messages=0 consumers=0`; `portfolio-risk.commands.dlq messages=0`; health `commandsDlqDepth=0`; `eventsDlqDepth=0`. `portfolio-risk.simulation messages=0 consumers=1`; `portfolio-risk.simulation-completed messages=0 consumers=1`; `portfolio-risk.risk-limits messages=0 consumers=1`. **Zero unexpected DLQ.** Known intentional poison test remnants + historical pre-Phase4H `dead_lettered` `SimulationCompletedEvent` documented in Phase4I; historical `archive-and-acknowledge`, `xDeathAvailable=false`, `xDeathCount=3`, `failureReason=RetryableMessageException`, audit `simulation.completed.deadletter.reconciled`, `x-death`, `xDeath`, `xDeathCount`, `xDeathAvailable`, `x-death`. No purge. No synthetic event injected.

**Duplicate query results on scratch Compose + `SimulationCompletedEventConsumerTests`.**
```
RiskCalculation|0
SimulationResult|0
RiskHistory|0
RiskLimitBreach|0
audit|0
idempotency|0
```
The scratch query checks `request_id`, `risk_calculation_id`, `(organization_id,source_risk_calculation_id,calculation_type)`, `idempotency_key`, `audit.Id`, `(OrganizationId,Key)`, plus `simulation.completed.observed`, `audit`, `idempotency`, `ConsumerKeyExistsAsync`. **No duplicate `RiskCalculation`, `SimulationResult`, `RiskHistory`, `RiskLimitBreach`, `audit`, `idempotency`.** Consumer duplicate test checks exactly one `audit`, one `idempotency`, no extra `RiskCalculation`, `SimulationResult`, `RiskHistory`, `RiskLimitBreach`. `RiskLimitEvaluationConsumer`; `ConsumerKeyExistsAsync`.

### Health + infrastructure + FastAPI rollback
**Scratch Compose verification.** `docker compose -f docker-compose.phase2.yml up --build -d`, scratch project `portfolio-risk-phase4j`, separate volumes + ports; no existing `portfolio-risk-phase2` data touched. Migrations applied to scratch DB.
- `GET /health/ready-phase4e`. Final `status=Healthy`. Checks `postgresql`, `redis`, `rabbitmq`, `worker`, `outbox_publisher`, `python_risk_engine`. `rabbitmq`. `simulationConsumers=1`; `riskLimitConsumers=1`. `commandsDlqDepth=0`; `eventsDlqDepth=0`.
- `GET /health`. `GET /health/live`. `GET /health/ready`. `GET /health/ready-phase4e`. FastAPI scratch + source `GET /health`.
- `docker compose ps`, `docker compose logs`, `rabbitmqctl list_queues`, `rabbitmqctl list_bindings`, PostgreSQL `outbox_messages`, `risk_calculations`, `simulation_results`, `risk_history`, `risk_limit_breaches`, `audit_logs`, `idempotency_records`.
- **No actual synthetic market data.** Fresh scratch has no approved `DailyPrice` data; no market data inserted; no synthetic event published; calculation + event consumption verified against existing repo test fixtures + recorded Phase4H evidence. No claim real production event in scratch.

**FastAPI documented rollback + operational.** `backend/app/main.py` unchanged routes + FastAPI app; `backend` `184`. `docs/architecture/rollback-capability-matrix.md`. `docs/architecture/fastapi-authorization-parity-decision.md`. `docs/architecture/phase4f-rollback-runbook.md`. `docs/architecture/phase4g-rollback-validation-report.md`.
```
NEXT_PUBLIC_USE_FASTAPI_ROLLBACK=true
NEXT_PUBLIC_FASTAPI_API_URL=http://localhost:8000/api/v1
# FastAPI base restore only; sync mode; no async + Phase4E under FastAPI-only.
# emergency safeguards + max 4h + ASP.NET restore.
```
`NEXT_PUBLIC_USE_FASTAPI_ROLLBACK=false`. `NEXT_PUBLIC_API_URL`. `NEXT_PUBLIC_API_BASE_URL`. `NEXT_PUBLIC_FASTAPI_API_URL`. `NEXT_PUBLIC_API_URL_FASTAPI`. `NEXT_PUBLIC_FASTAPI_API_BASE_URL`. `NEXT_PUBLIC_API_ROLLBACK`. `NEXT_PUBLIC_FASTAPI_ROLLBACK`. FastAPI retains `historical`, `parametric`, `monte_carlo`, legacy historical fallback. No response shape change.

---

## Execution gates - actual output

### Backend FastAPI
```
cd backend
venv/Scripts/python.exe -m pytest app/tests -q
→ 184 passed, 9 warnings in 29.66s
```
Baseline `184 passed, 9 warnings`. One parallel-contention run reported `184 passed, 8 warnings`; clean standalone re-gate reports `184 passed, 9 warnings`. No test count change.

### Python risk engine / gRPC
```
cd python-risk-engine
../backend/venv/Scripts/python.exe -m pytest tests -q
→ 70 passed in 22.41s
```
Baseline `70 passed`. Contracts unchanged.

### .NET `189` + `phase4j-final.trx`
```
cd src
dotnet restore PortfolioRisk.sln
→ success
dotnet build PortfolioRisk.sln --no-restore -warnaserror
→ 0 Warning(s); 0 Error(s)

cd tests
dotnet restore PortfolioRisk.Tests.sln -p:NuGetAudit=false
dotnet test PortfolioRisk.Tests.sln --no-restore -p:NuGetAudit=false --logger "trx;LogFileName=phase4j-final.trx"
→ 189 passed, 0 failed, 0 skipped
```
Per project `phase4j-final.trx`; 7 result files; total `189`.
- `PortfolioRisk.Domain.Tests` `9`.
- `PortfolioRisk.Application.Tests` `60`.
- `PortfolioRisk.ContractTests` `17`.
- `PortfolioRisk.WorkerTests` `17`.
- `PortfolioRisk.Infrastructure.Tests` `34`.
- `PortfolioRisk.ArchitectureTests` `18`.
- `PortfolioRisk.Api.IntegrationTests` `34`.
Correct project name is `PortfolioRisk.Domain.Tests`, output shown `PortfolioRisk.DomainTests.dll`.
Filtered verification `SimulationCompletedEventConsumerTests` `4 passed`; `Phase4eRiskManagementTests` `8 passed`.

**Restore note - no repo package change.** Final verification uses `-p:NuGetAudit=false`. Without it, `dotnet restore PortfolioRisk.Tests.sln` in `tests/` currently fails `NU1903` because `CentralPackageTransitivePinningEnabled` resolves transitive `Microsoft.Bcl.Cryptography` `10.0.2` with known advisory `GHSA-jhxf-6qff-p2jg`; source app has accepted pin `Microsoft.Bcl.Cryptography` `10.0.16`. This Phase4J does not add an OTLP pin + does not alter package files. Source `dotnet restore PortfolioRisk.sln` succeeds. `-warnaserror` build + all `189` tests passed. No claim restore passed in tests without `NuGetAudit=false`.

### Frontend
```
cd frontend
npm run build
→ production build succeeds
NEXT_PUBLIC_USE_FASTAPI_ROLLBACK=true NEXT_PUBLIC_FASTAPI_API_URL=http://localhost:8000/api/v1 npm run build
→ production build succeeds
npm run test:phase4f
→ 1 suite passed; 12 tests passed
npm run test:quarantine
→ 2 suites passed; 22 tests passed; 0 failed
```
Pre-existing quarantined inventory separately verified: full Jest `15 failed + 2 passed`; `41 failed + 37 passed`; `78 total`. No test weakening.

### Scratch verification + cleanup
- FastAPI `capture_logs`.
- FastAPI retained `run_simulation` seeded reproducibility + unseeded scratch checks.
- `MeterListener`.
- `structlog`.
- FastAPI `PyJWT` was temporarily checked in scratch venv then **uninstalled**; no repo `requirements*.txt`, `pyproject`, package, lock, source auth change.
- Scratch repo leftovers removed.

---

## Phase4J changes
- `backend/app/main.py`: additive `create_app()` startup `logger.warning(...)` for bounded emergency FastAPI rollback + no JWT/authz/tenant + secure ASP.NET + feature loss; no route/service/schema/model/test/response change.
- `docs/architecture/fastapi-authorization-parity-decision.md`.
- `docs/architecture/rollback-capability-matrix.md`.
- `docs/architecture/phase4i-closure-readiness.md`.
- `docs/architecture/phase4j-conditional-closure-report.md`.

**No other repo source changes.** No commits.
