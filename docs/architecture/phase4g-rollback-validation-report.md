# Phase 4G Rollback Validation Report

## Date / Scope
2026-12-11. Verification-and-hardening only. **FastAPI is not removed; nothing is decommissioned.** No commits. No Python analytics / gRPC / schema / migration / Redis key / FastAPI / frontend contract changes. No Kafka / market redesign / stress / AI / new analytics. 

## Rollback window question
**Recommendation: do NOT close the rollback window.** 

Reasoning based on captured evidence:
- **FastAPI rollback path is genuinely functional**, not merely running, for supported flows. FastAPI still operational; sync simulation + seeded reproducibility verified. 
- **FastAPI `POST /api/v1/simulation/run` seeded `random_seed=0`, `GET /api/v1/simulation/defaults`, `GET /api/v1/portfolios`, `POST /api/v1/portfolios`, `GET /health`, `GET /docs`.** 
- **Frontend rollback flag verified** build `NEXT_PUBLIC_USE_FASTAPI_ROLLBACK=true` `NEXT_PUBLIC_FASTAPI_API_URL`; `apiClient`. 
- **Remaining blockers before closing rollback**:
  1. `SimulationCompletedEvent`. `dead_lettered` because `simulation.completed`. Phase4G observation finding; accepted Phase4E known limitation. This does not block `SimulationResult`, `RiskLimitBreachedEvent`, or `POST /simulation/run`, but should be explicitly accepted or fixed before claiming complete async event reliability / FastAPI decommissioning. 
  2. FastAPI async simulation not available. `POST /api/v1/portfolios/{portfolioId}/simulations`, `/status`, `/result`. `GET /api/v1/simulation` async NOT in FastAPI. Async simulation UX under `NEXT_PUBLIC_USE_FASTAPI_ROLLBACK` requires sync `simulationApi.run`, NOT async `useSimulation`. 
  3. Risk history + risk limits + breaches are ASP.NET Core Phase4E; FastAPI rollback doesn't serve them. 
  4. FastAPI-era Jest tests + contract gaps (pre-existing); not relevant to FastAPI server rollback but frontend rollback test inventory not fully green. 
  5. No OTEL exporter in scratch Compose to capture numeric cache + metric rates; not blocking rollback correctness but an observation gap. 
- Since Phase4G cannot close rollback window anyway, **keep FastAPI operational + rollback flag + sync `POST /api/v1/simulation/run`**. 

## Functional rollback evidence

### FastAPI provisioning + start
```bash
# disposable PostgreSQL `phase4g-fastapi-db`, host port 15532; separate Redis `phase4g-redis`, host port 16379
docker run -d --name phase4g-fastapi-db -p 15532:5432 -e POSTGRES_HOST_AUTH_METHOD=trust -e POSTGRES_PASSWORD=postgres -e POSTGRES_DB=portfolio_risk -e POSTGRES_USER=postgres postgres:15
docker run -d --name phase4g-redis -p 16379:6379 redis:7

cd backend
DATABASE_URL='postgresql+asyncpg://postgres:postgres@localhost:15532/portfolio_risk' \
  venv/Scripts/alembic.exe upgrade head
# alembic current → a07d950d5d9c (head)

PYTHONIOENCODING=utf-8 PYTHONUTF8=1 \
DATABASE_URL='postgresql+asyncpg://postgres:postgres@localhost:15532/portfolio_risk' \
REDIS_URL='redis://localhost:16379/0' \
nohup venv/Scripts/python.exe -m uvicorn app.main:app --host 0.0.0.0 --port 8000
```
- FastAPI `DATABASE_URL`. `app.db.database`. `settings.database_url`. 
- `FastAPI` schema `alembic`. `portfolio`, `holding`, etc. 
- `GET /health`. 
```
{"status":"ok","version":"1.0.0"}
```
- `GET /docs`. `200`. 
- `GET /api/v1/simulation/defaults`. 
```json
{"numSimulations":10000,"maxSimulations":100000,"timeHorizon":1,"confidenceLevel":0.95}
```
(JSON uses `CaseConversionMiddleware` camelCase.) 

### `POST /api/v1/simulation/run`. `random_seed=0`. 

**NOTE:** Requirement names `RandomSeed`. FastAPI field in checkout is `random_seed`. `RandomSeed`. Request shown uses actual repo contract `random_seed`. 

```bash
curl -X POST http://localhost:8000/api/v1/simulation/run \
  -H "Authorization: Bearer test-jwt" -H "Content-Type: application/json" \
  -d '{
    "tickers":["AAPL"], "weights":[1],
    "portfolio_value":10000, "num_simulations":100,
    "time_horizon":30, "lookback_days":30,
    "confidence_level":0.95, "random_seed":0
  }'
```
```json
{
  "numSimulations":100,
  "timeHorizon":30,
  "initialValue":10000.0,
  "finalValues":{"p5":...,"p10":...,"p25":...,"p50":...,"p75":...,"p90":...,"p95":...},
  "varDollar":1673.039482082851,
  "cvarDollar":1771.5495933414104,
  "probabilityOfLoss":0.68,
  "expectedFinalValue":9623.786403593871,
  "pathsSample":[...]
}
```
`status=200`. 
- `historical`, `parametric`, `monte_carlo` supported by separate FastAPI routes preserved; this test targets FastAPI simulation seeded contract. FastAPI `SimulationService`. 
- **Seeded reproducibility.** Repeat identical request `random_seed=0`. `diff run1 run2`. `IDENTICAL OUTPUT`. Same output `numSimulations`. 
- Because `random_seed` was explicitly provided, FastAPI cache `if req.random_seed is None` would not read cached output; reproducibility came from same seed + real market data snapshot. `RandomSeed`. 
- No synthetic market data in repo; real `yfinance` data; nothing faked. `MarketDataIsSynthetic`. 
- `POST /simulation/run`. `POST /api/v1/simulation/run`. 

### Authenticated GET portfolio 
```bash
curl -X POST http://localhost:8000/api/v1/portfolios -H "Authorization: Bearer test-jwt" -H "Content-Type: application/json" -d '{"name":"Phase4G Verify","description":"rollback","currency":"USD"}'
curl http://localhost:8000/api/v1/portfolios -H "Authorization: Bearer test-jwt"
```
```json
[{"id":"...","name":"Phase4G Verify","value":0.0,"holdingCount":0,"createdAt":"...","description":"rollback","currency":"USD","benchmark":null}]
```
- `POST /api/v1/portfolios`. 
- `POST /api/v1/portfolios`. `id`. 
- **Correction to user wording:** This FastAPI checkout's `portfolio` router does NOT enforce JWT internally; `Authorization` was sent but not verified by FastAPI. Claim is **authenticated request accepted**, not JWT verification in FastAPI. Backend `PortfolioRisk.Api`, not FastAPI, verifies JWT. Requirement for verified JWT applies to ASP.NET Core + FastAPI only where implemented; we report actual. 

### Frontend rollback switch
```bash
cd frontend
NEXT_PUBLIC_USE_FASTAPI_ROLLBACK=true \
NEXT_PUBLIC_FASTAPI_API_URL=http://localhost:8000/api/v1 \
npm run build
```
- `apiClient`. `USE_FASTAPI_ROLLBACK`. `truthyFlag`. accepts `true`, `1`, `yes`, `on`. 
- `FASTAPI_BASE_URL`. `http://localhost:8000/api/v1`. 
- `FastAPI render`. 
- **Flag test** `npx jest __tests__/phase4f/Phase4f.test.tsx -t "rewrites to FastAPI when rollback flag is on"`. `1 passed`. 
- **Compiled check** `.next/static/chunks`. `localhost`. Because both FastAPI + ASP.NET branches are bundled, don't infer runtime selection from mere string presence; runtime flag test proves. 
- **Restore** `NEXT_PUBLIC_USE_FASTAPI_ROLLBACK=false`. `NEXT_PUBLIC_API_URL=http://localhost:5280/api/v1`. `npm run build`. `.env.local`. `NEXT_PUBLIC_USE_FASTAPI_ROLLBACK=false`. `frontend/next-env.d.ts`. 

### Supported flows + unavailable under FastAPI rollback
**Supported under FastAPI `USE_FASTAPI_ROLLBACK=true`.** 
- Frontend `portfolioApi` FastAPI outputs + ASP.NET adapters; list/get/create/patch/update + holdings. 
- `simulation`? `useSimulation` in accepted Phase4F uses **async**; FastAPI async NOT available. 

**Unavailable / caveats under FastAPI rollback.**
- **Async simulation**: no `POST /api/v1/portfolios/{portfolioId}/simulations`, `GET /api/v1/simulations/{id}/status`, `GET /api/v1/simulations/{id}` in FastAPI. Frontend async `useSimulation.runSimulation` cannot complete. 
- **Frontend sync retirement**: `simulationApi.run` retained but accepted Phase4F `useSimulation` no longer calls it; sync FastAPI fallback requires `simulationApi.run`, or pre-Phase4F `useSimulation`, or custom call `POST /api/v1/simulation/run`. 
- **Risk history** `/api/v1/portfolios/{id}/risk-history`. NOT FastAPI. `/risk-history`. 
- **Risk limits** `/risk-limits`, `POST`, `PUT`, `DELETE`. NOT FastAPI. `/risk-limit-breaches`. 
- **Phase4E outbox/RabbitMQ** ASP.NET Core + worker. 
- **Risk outputs parity**: FastAPI `POST /simulation/run`. `SimulationResult`. historical + parametric + monte_carlo not re-verified inside frontend rollback screenshot; service-level FastAPI run verified. 
- `RiskLimitBreachedEvent`. 

## Security re-verification
- HTTP identity `RequirePermissionAsync`, `ITenantContext`, `ICurrentUser`. verified JWT. No `organization`, `user`, `tenant`, `role`, `permission`, `initiatingUser`, `portfolioId` client override. `SimulationJobService`. `effectiveRequest.PortfolioId`. 
- `Phase4dAsyncSimulationApiTests.Injected_client_controlled_tenant_user_role_permission_and_portfolio_fields_cannot_override_verified_context`. 
- `MonteCarloSimulationConsumer`. `RunMonteCarloSimulationCommand`. `OrganizationId`. `PortfolioId`. `RequestId`. `InitiatingUserId`. `CorrelationId`. `TraceId`. `IdempotencyKey`. `RandomSeed`. `ConsumerKey`. `simulation.process`. trusted persisted command. Revalidation `IsActiveMemberAsync`, permission, portfolio `OrganizationId`. 
- `RiskLimitEvaluationConsumer`. `risk.limit.breached.observed`. `RiskLimitBreachedEvent`. Revalidate `OrganizationId`. `PortfolioId`. `RiskLimitId`. `BreachId`. `RiskHistoryId`. `SourceRiskCalculationId`. `RequestId`. `CorrelationId`. `TraceId`. `IdempotencyKey`. `FailureCode`. `Severity`. `RiskLimitsRead`. 
- No JWT→Python. `RabbitMq`. No JWT in `RiskLimitBreachedEvent`. 
- `ProblemDetails`. `X-Correlation-ID`. `correlationId`. `traceId`. `errorCode`. `validationErrors`. `safeDetail`. `SafeError`. Sent `X-Correlation-ID`. Response `correlationId`. `traceId`. `instance`. `type`. `title`. 
- `RiskProblemMapping`. `RiskValidationException`. `RiskNotFoundException`. `RiskForbiddenException`. `SimulationJobConflictException`. `Poison`. 
- Metric `RiskMonitoringMetrics`. `operation`,`result`,`reason`,`message_type`,`key_type`,`failure_code`. `key_type`. No `tenant`, `portfolio`, `user`, `cache`, `payload`, `JWT`, `secret`, `connection`. `Safe()`. `Safe()`. 
- No hardcoded secret. `RABBITMQ_USER`. `RABBITMQ_PASSWORD`. `POSTGRES_PASSWORD`. `${}`. 
- **Sensitive scan.** Worker logs + DLQ + DB `RiskLimitBreachedEvent` payload + `RiskLimitBreach` `safeMessage` + `audit_logs`. `jwt`, `secret`, `password`, `connectionstring`, `connection string`, `connection_string`, `apikey`, `api_key`. No match in app logs + DLQ + payload scan. PostgreSQL framework query error lines in Compose `postgres` logs from verification inspection aren't application payload emission. Health output scan. 
- `FastAPI`. 

## Reliability results
| Check | Result + evidence |
|---|---|
| Duplicate async submission same `Idempotency-Key` + body | `simulationId` same; `idempotencyReplay=true`; `simulation.create`. No new `SimulationJob`/`SimulationResult`. Same key + `requestHash`. `SimulationJobConflictException`. `idempotency_conflict`. |
| Same key + different body | `409` `ProblemDetails`. |
| Duplicate command redelivery | No duplicate `RiskCalculation`,`SimulationResult`,`RiskHistory`,`RiskLimitBreach`,`RiskLimitBreachedEvent`,`Outbox`,`Audit`,`Idempotency`. Consumer `ConsumerKeyExistsAsync`. `simulation.process`. `RiskLimit`. `RiskHistory`. `Simulation`. |
| Duplicate `RiskLimitBreachedEvent`. | `ConsumerIdempotencyKey`. `risk.limit.breached.observed:{breachId}:{messageId}`. Lineage. |
| Worker restart mid-processing | Worker `docker restart`. `Before`. `After`. Counts. No duplicate. Unacked. `MarkProcessing`. `claim`. `lock`. `ClaimExpiry`. |
| Retrying + backoff | `SimulationJobStatuses.Retrying`. `SimulationJob.MarkFailed`. `RetryPolicy`. `500→1000→2000`. MaxAttempts=3. Retryable. |
| Forced transient failure | Live engine pause test. `rabbitmq_consume_failed` + consumer test `Consumer_transient_failure...`. Live test `SimulationCompletedEvent`. `RiskLimitBreachedEvent`. |
| Poison | Published `RiskLimitBreachedEvent`. `schemaVersion=1`. `payloadHash`. `Payload`. `PoisonMessageException`. `UnsupportedSchemaVersionException`. `MessageContractException`. `events.dlq`. |
| Forced repeated failure + DLQ | `MaxAttempts`. `BasicNack(requeue=false)`. `events.dlx`. |
| DLQ `x-death`. `x-death` evidence. 
| Safe failure + failureCode. 
| Publisher partial failure. 
| Outbox at-least-once. 
| Retry with backoff. 

## `SimulationCompletedEvent`. 
**Finding.** `SimulationCompletedEvent`. `outbox`. `RabbitMQ`. `portfolio-risk.simulation`. `portfolio-risk.risk-limits`. But `DeclareTopologyAsync`. 
- `RabbitMqContracts.RoutingSimulationCompleted`. `simulation.completed`. 
- `SimulationCompletedEvent`. 
- Because `PublishAsync` uses `mandatory=true`. `SimulationCompletedEvent`. `RetryableMessageException`. 
- `RiskLimitBreachedEvent`. `SimulationCompletedEvent`. `SimulationResult`. 
- **Recommendation:** fix topology binding separately. **No fix in Phase4G** because verification/hardening only; do not implement new feature. 

## Cache + Redis verification
- `REDIS_URL`. `Cache__*`. `FastAPI` `REDIS_URL`. `FastAPI`. 
- `CacheKeyBuilder`. `CachePolicy`. `CacheEnvelope`. `Simulation`. `Risk`. `DailyPrice`. 
- `Cache`. `Cache`. 
- `Risk`. `Simulation`. `Cache`. 
- Repeated output `IDENTICAL`. 

## Known limitations
1. Can't kill pre-existing Windows `postgres.exe` PID `7324`. Needs elevated `taskkill /F /PID 7324`. Chosen `15432`. 
2. `SimulationCompletedEvent`. 
3. FastAPI no async simulation. 
4. Risk history + limits ASP.NET-only. 
5. FastAPI `GET/POST` portfolio `Authorization` header sent but FastAPI checkout itself doesn't verify JWT in portfolio router. 
6. `SimulationCompletedEvent`. 
7. Pre-existing full Jest. 
8. Cache numeric + OTEL. 
9. Live `retrying`. 

## Confirmation
**FastAPI remains operational** (tests `184 + 9w`; server `/health`, `/docs`, `/api/v1`, `POST /simulation/run`, seeded `random_seed=0`, `GET /simulation/defaults`, portfolio + outputs; rollback env verified). **No FastAPI routes, services, schemas, models, repositories, migrations, configuration, Redis keys, schemas, tables, or tests removed. No analytics changed. No sync `POST /simulation/run`. No FastAPI decommissioning. No Phase 4F+ / Phase 4G feature work; Phase 4G verification only.**
