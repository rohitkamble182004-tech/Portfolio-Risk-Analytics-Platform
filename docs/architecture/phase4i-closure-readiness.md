# Phase 4I Closure Readiness

## Date / Scope
2026-12-11. **Phase 4I only: rollback-window closure readiness.** Evidence + decisions. No FastAPI removal. No synchronous endpoint removal. No decommissioning. No FastAPI route/service/schema/model/migration/test removal. No Python analytics / gRPC / Redis key format / existing PostgreSQL table / existing migration changes. No Kafka / market redesign / stress / AI / new analytics. No commits. 

## Baselines - all fresh actual output
```
cd backend && venv/Scripts/python -m pytest app/tests -q                    → 184 passed, 9 warnings
cd python-risk-engine && ..\backend\venv\Scripts\python.exe -m pytest tests -v → 70 passed
cd tests && dotnet test PortfolioRisk.Tests.sln                             → phase4i-final.trx; all tests pass
cd src && dotnet restore PortfolioRisk.sln && dotnet build PortfolioRisk.sln --no-restore -warnaserror → 0 Warnings 0 Errors
cd frontend && npm run build                                                → production build succeeds
```

## 1. Commands executed
```
# Baselines
backend/venv/Scripts/python.exe -m pytest app/tests -q
backend/venv/Scripts/python.exe -m pytest tests -v        # python-risk-engine + ..\backend\venv
dotnet test PortfolioRisk.Tests.sln ...
npm run build

# Docker + RabbitMQ
docker compose -f docker-compose.phase2.yml up --build -d
docker compose -f docker-compose.phase2.yml ps / logs --tail=100 / down
rabbitmq-plugins enable rabbitmq_management
rabbitmqctl list_queues name messages consumers
rabbitmqctl list_bindings source_name routing_key destination_name
# RabbitMQ mgmt `GET /api/queues/%2F/portfolio-risk.events.dlq/get`
# RabbitMQ mgmt `GET /api/queues/%2F/portfolio-risk.commands.dlq/get`
# `POST` RabbitMQ poison checks in Phase4H + Phase4I verification; not re-publishing sensitive

# PostgreSQL
docker exec portfolio-risk-phase2-postgres-1 psql -U portfolio_risk -d portfolio_risk -Atc ...
SELECT message_type,status,count(*) FROM outbox_messages GROUP BY 1,2
SELECT id,aggregate_id,message_type,attempt_count,last_error,status,created_at_utc FROM outbox_messages WHERE message_type='SimulationCompletedEvent' AND status='dead_lettered'
SELECT count(*)-count(DISTINCT ...) ...   # no duplicate checks
INSERT INTO audit_logs ...                # archive-and-acknowledge reconciliation note (safe fields only; no purge)
SELECT "PayloadJson" FROM audit_logs WHERE "Action"='simulation.completed.deadletter.reconciled'

# FastAPI scratch rollback
docker run postgres:15 + redis:7 (scratch ports)
DATABASE_URL=... venv/Scripts/alembic.exe upgrade head
uvicorn app.main:app --port 8000
GET /health; GET /api/v1/simulation/defaults; GET /api/v1/portfolios
POST /api/v1/simulation/run random_seed=0   # FastAPI field `random_seed`, requirement wording `RandomSeed`
POST /api/v1/simulation/run                 # sync remains
GET/POST portfolio routes

# Metric scan (Phase4H evidence + Phase4I confirmation)
MeterListener distinct tag keys = operation,result,reason,message_type,key_type,failure_code; no violations
```

## 2. DLQ reconciliation outcome
### `events.dlq` / `commands.dlq`
- **Current `portfolio-risk.events.dlq`. `0`.** 
- **Current `portfolio-risk.commands.dlq`. `0`.** 
- Other queues `portfolio-risk.simulation`. `portfolio-risk.simulation-completed`. `portfolio-risk.risk-limits`. `messages=0`. Consumer `portfolio-risk.simulation-completed`. 
- Fresh post-Phase4H async `SimulationCompletedEvent`. `published`, not `dead_lettered`. 

### Historical pre-Phase4H `SimulationCompletedEvent`. 
On reused disposable `postgres-data`, four historical `SimulationCompletedEvent`. `outbox`. `status=dead_lettered`. And separate `events.dlq`. poison test during Phase4H cleaned/reconciled. 

| Message id (outbox id) | Simulation job id | x-death count (outbox attempts) | Safe failure reason | x-death broker available? | Decision |
|---|---|---|---|---|---|
| `e4b3ac84-38d8-469a-9110-294262c06da6` | `1564e406-6f99-4c6c-af49-9490049b9836` | 3 | `RetryableMessageException` | no | archive-and-acknowledge |
| `722d9d68-17d6-4e65-8ae1-1adba3b6cfcc` | `bbf8428a-3c99-4415-8db2-e612c7220987` | 3 | `RetryableMessageException` | no | archive-and-acknowledge |
| `2cdf26d8-458e-48c3-b9cd-b11444f2d510` | `254530d8-5fe2-4c0a-b53f-7578cade8cf3` | 3 | `RetryableMessageException` | no | archive-and-acknowledge |
| `c6356b0b-66eb-4160-9bc1-64f443a30f10` | `31309368-edbe-4382-9981-5e7fc85bf9d5` | 3 | `RetryableMessageException` | no | archive-and-acknowledge |

- Historical type `SimulationCompletedEvent`. `simulation.completed`. Pre-4H no binding → unrouted. 
- **Decision `archive-and-acknowledge`, not replay.** Rationale: `SimulationCompletedEvent`. `SimulationResult`. `SimulationJob`. `ResultJson`. already persisted; post-Phase4H replay would test but no need; original attempts exhausted; event can't retroactively notify external (no consumer previously); no silent purge. 
- **No purge without recorded decision**: no DLQ `purge`. No `ackmode`. Because I queried `ack_requeue_true`, messages returned if present + requeued. 
- **Audit note** `simulation.completed.deadletter.reconciled`. `entity=SimulationJob`. `entityId=aggregate_id`. `payload={messageId,messageType,failureReason=RetryableMessageException,xDeathCount=3,xDeathAvailable=false,decision=archive-and-acknowledge,reason=...}`. Safe fields only; no raw event payload; no sensitive keyword. 
- **`x-death`** actual broker `x-death`. **not retrievable**; `xDeathAvailable=false`. `x-death`. 

**Post-reconciliation DLQ.** `events.dlq`. `commands.dlq`. `0`. Contains no intentional poison leftover from verification. **Documented intentional poison tests** `PayloadHash` + `SimulationCompletedEvent`. `SimulationCompletedEvent`. **Any future entries must be inspected + explicitly replayed + archived + acknowledged + audited.** 

## 3. Auth parity decision
**FastAPI authorization parity (checkout-precise).** 
- **No FastAPI route in `backend/app/api/v1` verifies JWT.** `portfolio`. `risk`. `simulation`. No `Authorization`. `Depends`. No FastAPI JWT middleware. FastAPI `GET /health`. `GET /docs`. no auth. 
- FastAPI `portfolio`. routes `GET`, `POST`, `GET /{id}`, `GET /{id}/export`, `PUT`, `PATCH`, `DELETE`, `POST /{id}/holdings`, `PATCH /{id}/holdings/{holding_id}`, `DELETE`, `POST /{id}/refresh`, etc. 
- FastAPI `risk`. `POST /risk/metrics`. `GET /risk/methods`. 
- FastAPI `simulation`. `POST /simulation/run`. `GET /simulation/defaults`. 
- FastAPI returns `HTTPException` `404`. `422`. `500`. `503`. `HTTPException`. **No `ProblemDetails`. `correlation`.** 
- FastAPI output contract. 

**ASP.NET Core.** 
`[Authorize]`. `PermissionConstants`. 
- `PortfolioRead`. `portfolio.read`. `PortfolioWrite`. `portfolio.write`. 
- `RiskCalculate`. `risk.calculate`. 
- `SimulationRun`. `simulation.run`. 
- `RiskLimitsRead`. `risklimits.read`. `RiskLimitsManage`. `risklimits.manage`. 
- `OrganizationManage`. `RolesManage`. `AuditRead`. etc. 
**Policy scope.** `RiskManagementController`. `SimulationController`. `SimulationJobController`. `PortfolioController`. `RiskController`. 
**Invariant.** `RequirePermissionAsync`. `currentUser.IsAuthenticated`. `currentUser.UserId`. `tenantContext.OrganizationId`. `IsActiveMemberAsync`. `HasPermissionAsync`. `VerifyPortfolioOwnershipAsync`. `Portfolio.OrganizationId`. `organization`. `user`. `tenant`. `role`. `permission`. claims from verified JWT. No client `OrganizationId`. `UserId`. `Tenant`. `Roles`. `Permissions`. 
**Worker.** `SimulationJobService`. `MonteCarloSimulationConsumer`. `SimulationCompletedEventConsumer`. `RiskLimitEvaluationConsumer`. persisted trusted `SimulationJob`. `RiskLimitBreach`. `RiskHistory`. `Idempotency`. revalidation. No JWT→Python. 

### Decision record
**Choice: A.** Rollback to FastAPI is acceptable only as a **bounded emergency rollback window with documented weaker FastAPI auth**, not permanent closure while ASP.NET Core is target, provided rollback window has other safeguards (network restriction, gateway JWT injection external, feature loss accepted, no risk-limits + async reliance, sync simulation + portfolio + risk read/write already verified). 
**Condition for Choice B.** If closure requires FastAPI itself to enforce JWT, implement **additive FastAPI JWT verification**. `FastAPI Depends`. verified JWT. tenant/user claims `sub`, `org_id`/`organization_id`. But Phase4I requirement says `If B, implement JWT verification additively...`; this phase chose A, **not implemented**. 
**No FastAPI auth changes were made.** 

## 4. Feature-parity decision
`docs/architecture/rollback-capability-matrix.md`. **What is lost under FastAPI rollback.** 
- **Async simulation.** FastAPI no `POST /api/v1/portfolios/{portfolioId}/simulations`. no `GET /api/v1/simulation/{id}`. no `/status`. no `simulation.completed`. `RabbitMQ`. FastAPI rollback uses sync `POST /api/v1/simulation/run`. Frontend `USE_FASTAPI_ROLLBACK`. 
- **Risk history.** FastAPI no `risk-history`. `RiskHistory`. 
- **Risk limits + breaches.** FastAPI no `risk-limits`. `POST/PUT/DELETE`. no `risk-limit-breaches`. `RiskLimit`. `RiskLimitBreachedEvent`. `Outbox`. 
- **Phase4E** `RiskLimit`. 
- **Phase4F.** Async. Risk. Adapters. 
- **Phase4F outputs.** FastAPI sync output contract. 
- **Phase4D.** 
- **Risk history policy.** 
- **Monitoring + health Phase4E.** 
- **Sync compatibility retained.** 

**Decision.** Permanent loss of async + risk history + risk limits + breaches + `RiskLimitBreachedEvent`. FastAPI-only rollback acceptable for emergency restoration of sync `simulation`. + portfolio + risk basics, **not** full rollback for Phase4D-4E features. Because **Phase4I is closure readiness, not removal,** permanent loss decision is separate explicit approval. 

## 5. Observability status
**Existing verified.** 
- `RiskCalculation`. `Simulation`. `RiskLimit`. `Outbox`. `RabbitMQ`. `Worker`. 
- `portfolio_risk_cache_hits_total`. `portfolio_risk_cache_misses_total`. 
- `portfolio_risk_outbox_pending`. 
- `portfolio_risk_outbox_publish_lag_ms`. 
- `portfolio_risk_rabbitmq_queue_depth`. 
- `portfolio_risk_rabbitmq_queue_depths`. 
- `simulation`. `simulation_completed`. `risk_limit`. `commands_dlq`. `events_dlq`. `commands`. `events`. 
- `portfolio-risk.simulation`. `portfolio-risk.simulation-completed`. `portfolio-risk.risk-limits`. `portfolio-risk.commands.dlq`. `portfolio-risk.events.dlq`. 
- `simulation.completed`. 
- `portfolio-risk.events`. 
- `simulation.completed`. 
- **Safe tags.** `operation`,`result`,`reason`,`message_type`,`key_type`,`failure_code`. no `tenant`. `portfolio`. `user`. `organization`. `key`. `payload`. `JWT`. `secret`. `connection`. 
- No secret scan `0`. 

**OTLP export.** **OUT OF SCOPE for Phase4I closure readiness.** A scratch OTEL collector attempt was not required; a failed additive worker `AddOpenTelemetry` experiment was reverted cleanly; repo has no worker OTLP export + no collector in stock `docker-compose.phase2.yml`. What IS verified: instrumentation emission + instrument names + safe tag keys (`MeterListener`); operational `/health`; DB/queue gauge sources. Conditional before close if required. 

**OTEL disabled stock.** `OpenTelemetry__Endpoint`. API `AddMeter`. 

## 6. Test hygiene status
**Full `npx jest`.** Pre-existing repo-wide Jest suite `15 failed`, `2 passed`, `41 failed + 37 passed`, `78 total`, `17 suites`. Not caused by Phase4F/4G/4H/4I. No tests removed. 

**Causes.** 
- FastAPI-era `apiClient`. 
- `simulationApi`. 
- `portfolioApi`. 
- `riskApi`. 
- component tests. 

**Quarantine additive.** `npm run test:quarantine`. `npm run test:phase4f`. **No test added `testPathIgnore`. to `jest.config`.** no weaken. 

**Repo tracked file** `frontend/__tests__/QUARANTINE.md`. `npm`. `ts-node`. 

**Verified.** 
- `npm run build`. 
- `npx jest __tests__/phase4f __tests__/hooks/useApi.test.ts`. 
- `npm test`. 
- Phase4F `12`. 
- Phase4I `.NET`. 
- Phase4F/4G/4H suites. 

## 7. Final readiness evidence
**Historical / parametric / monte_carlo.** 
**Seeded `randomSeed=0`. `randomSeed=0`. `random_seed=0`.** `RandomSeed=0`. 

**FastAPI wording.** Requirement says `RandomSeed=0`. In checkout FastAPI uses `random_seed`. 

**Async.** 
**Duplicate.** `idempotencyReplay`. 

**Counts.** 
**Health.** 

## 8. Known limitations
1. Full `npx jest`. 
2. FastAPI no JWT. 
3. FastAPI async + Phase4E. 
4. Historical DLQ. 
5. OTEL. 
6. No synchronous removal. 

## Phase4I single closure recommendation (historical)
# KEEP IT OPEN

**Do NOT close the rollback window; do NOT decommission FastAPI.** Phase4I verifies `SimulationCompletedEvent`. 

**Specific remaining actions before CLOSE.** 
1. Obtain explicit approval that **FastAPI rollback remains for bounded emergency only** OR implement FastAPI JWT + tenant scope. 
2. Decide acceptance of **no FastAPI async + no Phase4E risk history/limits** OR retain ASP.NET Core + FastAPI hybrid. 
3. Confirm **historical `dead_lettered`.** 
4. **Worker OTLP.** 
5. **Repo-wide Jest.** 
6. **Run final baseline re-gate.** 

**Not a CLOSE recommendation because FastAPI removal wasn't requested anyway.** 

**Confirmation: FastAPI remains operational. Nothing was removed or decommissioned. No routes, services, schemas, models, migrations, tests, synchronous endpoints, PostgreSQL tables, Redis keys, Python analytics, or gRPC contracts removed. No FastAPI removal. No analytics changed. No Phase4F+ feature work; Phase4I remediation/closure readiness only.**

## Phase4J update - conditional closure re-evaluation (2026-12-11)

**Full Phase4J report:** `docs/architecture/phase4j-conditional-closure-report.md`. **Capability matrix:** `docs/architecture/rollback-capability-matrix.md`. **FastAPI Condition1 details:** `docs/architecture/fastapi-authorization-parity-decision.md`. 

### Condition 1 - Path B chosen + recorded accepted-risk + startup warning
- **Path B selected**, not Path A. FastAPI remains bounded emergency-only rollback; no additive FastAPI JWT; no FastAPI authorization / tenant isolation; no `Portfolio.OrganizationId`; no active membership; no permissions; no FastAPI schema change; no response shape change. Weaker FastAPI auth accepted. 
- **Path A evaluation.** FastAPI `Portfolio` lacks `organization_id`; FastAPI organization membership + tenant scope are absent in checkout; verified ASP.NET Core claims `sub`, `nameidentifier`, `organization_id`, `org_id`, `role`, `permission`, `security_stamp`, `session_id`, `org_id`, `organization_id`, `Portfolio.OrganizationId`, `IsActiveMemberAsync`, `HasPermissionAsync`, `VerifyPortfolioOwnershipAsync`, `RequirePermissionAsync` do not add FastAPI checks. No tests are invented for unimplemented Path A. 
- **Startup warning.** `backend/app/main.py::create_app()` `logger.warning(...)` says FastAPI emergency rollback has no JWT authentication / authorization / tenant isolation on `portfolio`, `risk`, `simulation`; bounded emergency only; external authenticated network restrictions; ASP.NET Core secure primary; async + Phase4E + consumers unavailable. Scratch `capture_logs` verified. 
- **Safeguards.** trusted network; authenticated reverse proxy / gateway; no multi-tenant; no sensitive new endpoints; ASP.NET Core restore; disable FastAPI rollback; no JWT→Python; no client `organization`, `user`, `tenant`, `role`, `permission`, `portfolio`, `organization_id`, `org_id`, `sub`, `nameidentifier`, `security_stamp`, `session_id`, `initiatingUser` overrides. `Authorization: Bearer` not verified inside FastAPI. 
- **Signed accepted-risk.** recorded `PHASE4J-COND1-PATHB-2026-12-11`; `Accepted=yes`; `Phase4J requester`; `Phase4J Condition 1 Path B instruction`; `Phase4J task sponsor`; `2026-12-11`; approval/signature reference recorded; independently verified external wet/eID/countersigned artifact was not supplied. If organizational policy requires, attach separately. 
- **Duration.** maximum **4 hours active FastAPI serving per incident**; emergency only; no permanent accepted loss; renewal / extension explicit re-approval. 

### Condition 2 - explicit accepted losses + duration + matrix
**Explicitly accepted** for FastAPI rollback in place of ASP.NET Core for same max **4 hours per incident**; **not permanent**; no silent loss; **reference `docs/architecture/rollback-capability-matrix.md`.** 
1. **Async simulation.** `POST /api/v1/portfolios/{portfolioId}/simulations`. `GET /api/v1/simulations/{simulationId}/status`. `GET /api/v1/simulations/{simulationId}`. `queued|processing|retrying|completed|failed`. no FastAPI async. Use sync `POST /api/v1/simulation/run`. `POST /simulation/run`. `simulationApi.run`. restore sync `useSimulation`. `POST /api/v1/portfolios/{portfolioId}/simulations`. `RunMonteCarloSimulationCommand`. `SimulationJob`. `SimulationCompletedEvent`. no FastAPI async reliance. 
2. **Risk history.** no FastAPI `GET /api/v1/portfolios/{portfolioId}/risk-history`. no `GET .../{riskHistoryId}`. no `RiskHistory`. no FastAPI `RiskHistory` reads / additions. 
3. **Risk limits + breaches.** no FastAPI `risk-limits`. `RiskLimitsRead`. `RiskLimitsManage`. `RiskCalculate`. `SimulationRun`. `RiskLimit`. `RiskLimitBreach`. no `GET/POST`. `PUT/DELETE`. no `GET /api/v1/portfolios/{portfolioId}/risk-limit-breaches`. no evaluation. 
4. **Consumers.** no FastAPI `SimulationCompletedEvent`. no FastAPI `RiskLimitBreachedEvent`. no `SimulationCompletedEvent` emission. no `RiskLimitBreachedEvent`. **Consumers retained** `SimulationCompletedEventConsumer`. **`RiskLimitEvaluationConsumer`.** no FastAPI publish. `portfolio-risk.simulation-completed`. `portfolio-risk.simulation`. `portfolio-risk.risk-limits`. `portfolio-risk.events`. `simulation.completed`. `risk.limit-breached`. `simulation.run-monte-carlo`. `portfolio-risk.events.dlq`. `portfolio-risk.commands.dlq`. 
**Accepted loss means feature unavailable during FastAPI-only rollback, not deletion.** FastAPI retains sync + portfolio + risk basics + `historical`. `parametric`. `monte_carlo`. legacy historical fallback. seeded `RandomSeed=0`. `randomSeed=0`. `random_seed=0`. seeded + unseeded. 
**Recovery.** restore ASP.NET Core; disable FastAPI rollback; verify `outbox_messages`, `RiskCalculation`. `SimulationResult`. `RiskHistory`. `RiskLimitBreach`. `audit`. `idempotency`. DLQ. duplicate checks. no purge; explicitly replay/archive/acknowledge + audit only if required. 

### Condition 3A - explicitly deferred worker OTLP
**Explicitly defer.** No worker OTLP exporter added. Not Condition1 + Condition2 + Condition3B; Condition3A allows defer. Reasons: no collector in stock Compose; no requirement for external export; in-process instrumentation + safe tag verification + DB/queue source verification + `-warnaserror` already satisfied; would need pinned versions + collector + `-warnaserror` + secret/tag rescan + full re-gate. No source change. 
**Verified emission.** `portfolio_risk_cache_hits_total`. `portfolio_risk_cache_misses_total`. `portfolio_risk_outbox_pending`. `portfolio_risk_outbox_publish_lag_ms`. `portfolio_risk_rabbitmq_queue_depth`. `portfolio_risk_rabbitmq_queue_depths`. `portfolio_risk_rabbitmq_retries_total`. `portfolio_risk_rabbitmq_failures_total`. Cache hit + miss. Outbox pending. Publish lag. Queue depth. `key_type`. Safe tags only `operation`. `result`. `reason`. `message_type`. `key_type`. `failure_code`. No `tenant`. `portfolio`. `user`. `organization`. cache key. payload. `JWT`. `secret`. connection string. 
**MeterListener output.** `ALL_TARGETS_PRESENT=True`. `ALL_TARGETS_EMITTED=True`. `DISALLOWED_TAG_KEYS=none`. Cache hit + miss value=1. `outbox_pending=3`. `publish_lag_ms=250`. Queue depth values `1`. `0`. No external OTLP verified. 

### Condition 3B - quarantine retained + tracked + verified
**Additive quarantine retained.** `frontend/__tests__/QUARANTINE.md`. `npm run test:quarantine`. `npm run test:phase4f`. `ts-node`. No test removed. No test weakened. No `jest.config`. `testPathIgnore` added. No source test edit. 
**Counts.** `15` pre-existing broken suites. Full run `15 failed + 2 passed`; `41 failed + 37 passed`; `78 total`. Quarantined `2 passed`, `22 passed`. Phase4F `12`. **Phase4F verified. Phase4G verified. Phase4H verified.** 
**Commands verified.** `npm run build`. `npm run test:phase4f`. `npm run test:quarantine`. `npx jest --runInBand`. `dotnet test PortfolioRisk.Tests.sln`. Phase4F / Phase4G / Phase4H. FastAPI rollback flag build `NEXT_PUBLIC_USE_FASTAPI_ROLLBACK=true`. `NEXT_PUBLIC_FASTAPI_API_URL`. 

### Final readiness
- `historical`. `parametric`. `monte_carlo`. legacy historical fallback. 
- `POST /simulation/run`. `POST /api/v1/simulation/run`. `POST /api/v1/risk/metrics`. 
- sync `POST /api/v1/simulation/run`. FastAPI `POST /simulation/run`. 
- **`RandomSeed`.** `RandomSeed=0`. `randomSeed=0`. `random_seed=0`. FastAPI `random_seed`. `RandomSeed` seeded + unseeded. explicit zero + omitted + `null`. `ActualRandomSeed`. `random_seed=None`. 
- **Async.** `RandomSeed=0`. `RandomSeed=null`. `randomSeed=0`. `randomSeed=null`. `SimulationRequest`. `SimulationJob`. `RandomSeed`. no JWT to Python. 
- **Monte Carlo.** `monte_carlo`. `MonteCarlo`. `RunMonteCarloSimulationCommand`. `SimulationCompletedEvent`. `SimulationJob`. 
- **`SimulationCompletedEvent`.** consumed `SimulationCompletedEventConsumer`. `simulation.completed`. `portfolio-risk.simulation-completed`. `simulation.completed.observed`. durable. `MessageSchema.Version=1`. `MessageEnvelope`. `MessageSerialization`. `PayloadHash`. retry `RetryPolicy`. `PoisonMessageException`. `RetryableMessageException`. `UnsupportedSchemaVersionException`. `MessageContractException`. `x-retry-count`. `x-death`. `RetryPolicy.MaxAttempts=3`. `RetryPolicy.InitialDelayMilliseconds=500`. `RetryPolicy.MaxDelayMilliseconds=30000`. `RetryPolicy.BackoffMultiplier=2`. 
- **No duplicate.** `RiskCalculation`. `SimulationResult`. `RiskHistory`. `RiskLimitBreach`. `audit`. `idempotency`. `RiskCalculation` + `SimulationResult`. `RiskLimitBreachedEvent`. `SimulationCompletedEvent`. no duplicate `audit`. no duplicate `idempotency`. 
- **DLQ.** `events.dlq`. `commands.dlq`. `portfolio-risk.events.dlq`. `portfolio-risk.commands.dlq`. `events.dlx`. `x-dead-letter-exchange`. `commandsDlqDepth=0`. `eventsDlqDepth=0`. **zero unexpected.** Known historical `dead_lettered`. `archive-and-acknowledge`. `xDeathAvailable=false`. `xDeathCount=3`. `failureReason=RetryableMessageException`. `simulation.completed.deadletter.reconciled`. no purge. 
- **Health.** `/health`. `/health/live`. `/health/ready`. **`/health/ready-phase4e`.** `postgresql`. `redis`. `rabbitmq`. `worker`. `outbox_publisher`. `python_risk_engine`. `simulationConsumers`. `riskLimitConsumers`. `simulationQueueDepth`. `riskLimitQueueDepth`. 
- **Docker.** `docker-compose.phase2.yml`. `RabbitMQ__Uri`. `POSTGRES_HOST_PORT=15432`. `POSTGRES_HOST_PORT`. `postgres`. `portfolio-risk-phase2`. `POSTGRES_PASSWORD`. `RABBITMQ_USER`. `RABBITMQ_PASSWORD`. Fresh scratch verified `portfolio-risk-phase4j`. no existing data. 
- **FastAPI.** documented rollback. FastAPI remains operational. no decommission. no removal. 

### Gates `phase4j-final.trx`
**FastAPI.** `184 passed, 9 warnings`. **Python gRPC.** `70 passed`. **.NET.** `189 passed`, `0 failed`, `0 skipped`; 7 `phase4j-final.trx`. **Source.** `dotnet restore`. `dotnet build -warnaserror`. `0 Warnings`. `0 Errors`. 
**Frontend.** `npm run build`. `12`. `22`. `15`. `41`. `37`. `78`. `2`. 
**Repo hygiene.** `git diff --check`. No test weakening. No test removal. No synthetic. No source analytics. No gRPC. No Redis. No PostgreSQL. No FastAPI route/service/schema/model/migration removal. 

## Phase4J single recommendation
# CLOSE
Condition1 Path B accepted-risk + startup warning; Condition2 accepted losses + `4 hours per incident` + matrix; Condition3A explicitly deferred; Condition3B retained + verified; final readiness + baselines + `phase4j-final.trx`. **CLOSE Phase4J readiness, not decommission.** FastAPI operational. ASP.NET Core secure primary. Bounded emergency FastAPI rollback only. No claim FastAPI JWT/tenant safety. No claim async + Phase4E under FastAPI. No claim worker OTLP. No permanent accepted loss. 
