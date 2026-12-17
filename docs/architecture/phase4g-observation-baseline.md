# Phase 4G Observation Baseline

## Date / Scope
2026-12-11. **Phase 4G only: post-cutover observation + rollback validation.** No features. No FastAPI decommissioning. No repo analytics changes. No schema/migration changes. No Phase 4F+ work beyond accepted Phase 4A-4F. No Kafka, market redesign, stress testing, AI recommendations, or new risk analytics.

## Baselines (fresh, actual output)
```
cd backend && venv/Scripts/python -m pytest app/tests -q
  → 184 passed, 9 warnings in ~33s
cd python-risk-engine && ..\backend\venv\Scripts\python.exe -m pytest tests -v
  → ============================= 70 passed in ~10s ==============================
cd src && dotnet restore PortfolioRisk.sln && dotnet build PortfolioRisk.sln --no-restore -warnaserror
  → 0 Warning(s) 0 Error(s) Build succeeded.
cd tests && dotnet test PortfolioRisk.Tests.sln
      --logger "trx;LogFileName=phase4g-final.trx" --logger "console;verbosity=detailed"
  → merged total=185 executed=185 passed=185 failed=0 notExecuted=0
cd frontend && npm run build
  → ✓ Compiled successfully; static pages 8/8 + new /risk-history /risk-limits preserved + Phase4F; exit 0
```
.NET accepted baseline 184 + Phase4F `Phase4fFrontendCutoverTests` +1 = **185**; zero failed/skipped. Baseline "184 passed" from Phase4G prompt reconciles with accepted Phase4F additive test. FastAPI **184 + 9w**. Python **70**. `frontend/next-env.d.ts` restored; `tsconfig.tsbuildinfo` removed. `git diff --check`. 

### .NET per project + TRX
Domain 9 / Application 60 / Architecture 18 / Contract 17 / Infrastructure 34 / Api.Integration 34 / WorkerTests 13 = **185**; `tests/PortfolioRisk.*.Tests/TestResults/phase4g-final.trx`. 

## Environment normalization changes
Only **additive Compose env + port exposure**, no schemas/migrations. 

**`docker-compose.phase2.yml`.**
- `portfolio-risk-api`.`RabbitMQ__Uri: amqp://${RABBITMQ_USER}:${RABBITMQ_PASSWORD}@rabbitmq:5672/` (+ `RabbitMQ__PrefetchCount`, `depends_on.rabbitmq`); secrets via placeholders only. 
- `postgres`.`ports` `"${POSTGRES_HOST_PORT:-15432}:5432"`. 

**Port collision.** Pre-existing Windows `postgres.exe` (PID `7324`, Services session) listens host `5432`. Cannot kill without elevation. Container-internal API uses `postgres`. **Chosen Compose PostgreSQL host port `${POSTGRES_HOST_PORT:-15432}` = `15432`.** Container port `5432`. No second Docker PostgreSQL bound to `5432`. 
- In-cluster connection `Host=postgres;Port=5432;Database=${POSTGRES_DB:-portfolio_risk};Username=${POSTGRES_USER:-portfolio_risk};Password=${POSTGRES_PASSWORD}`. 
- Host verification `Host=localhost;Port=15432;Database=portfolio_risk;Username=portfolio_risk;Password=$POSTGRES_PASSWORD`. 
- Container `portfolio_db` (pre-existing) separate; not destroyed. 
- `POSTGRES_HOST_PORT`. 

**Chosen ports/connection strings.**
- API `localhost`. → `http://localhost:5280/api/v1`. 
- Frontend `NEXT_PUBLIC_API_URL=http://localhost:5280/api/v1`; `NEXT_PUBLIC_USE_FASTAPI_ROLLBACK=false`. 
- Compose `REDIS_URL=redis://redis:6379/0`. `REDIS_URL`. 
- RabbitMQ `amqp://${RABBITMQ_USER}:${RABBITMQ_PASSWORD}@rabbitmq:5672/`. `RabbitMQ__Uri`. 
- Worker `RabbitMQ__Uri`. 
- FastAPI rollback verification `DATABASE_URL=postgresql+asyncpg://postgres:postgres@localhost:15532/portfolio_risk`. `REDIS_URL=redis://localhost:16379/0`. 
- FastAPI `USE_FASTAPI_ROLLBACK`. 

**Verify.** `docker compose -f docker-compose.phase2.yml up --build -d`; `ps`; `/health/ready-phase4e`. All six checks Healthy. Original `REDIS_URL`, cache keys/settings, worker config, FastAPI, `REDIS_URL`, cache keys + serialization, PostgreSQL tables + migrations unchanged. No secrets committed. 

## Realistic workload + observation metrics
**Seed.** Disposable Compose PostgreSQL. `securities` + `daily_prices`. Real Yahoo Finance `yfinance` daily adjusted prices, 3 months (~64 trading days incl. `AAPL`,`MSFT`,`GOOG`,`AMZN`,`SPY`); inserted ~320 rows (no repo synthetic data; test data in disposable DB; verification only). Realistic portfolio `Phase4G Realistic`, 5 equal holdings, `AAPL`/`MSFT`/`GOOG`/`AMZN`/`SPY`. 

**Traffic.** `POST /api/v1/risk/metrics` `historical`, `historical` repeat, `parametric`, `monte_carlo`. `POST /api/v1/portfolios/{portfolioId}/simulations`. `monte_carlo` async `numSimulations=1000`, `timeHorizon=30`, `lookbackDays=60`, `confidenceLevel=.95`. **seeded `randomSeed=0`, unseeded, `randomSeed=123`.** `Idempotency-Key`. 
- historical output `varDollar≈1399.47`, `cvarDollar≈1609.08`, `varPct≈.02799`, `cvarPct≈.03218`, `sharpe`, `sortino`, `maxDrawdown`, `annualized*`. 

**Job status + completion.** `SimulationJobCreated.status=queued`. Poll `GET /status`. `queued→processing→completed`. Observed `processing→completed` after submission `queued`. Final `status=completed`. `GET /api/v1/simulations/{id}` `SimulationResult`. `time_to_complete` `2-6s`. `attemptCount=1`. `failureCode=null`, `safeError=null`. 

**Seeded reproducibility.** `randomSeed=0`. Two independent `Idempotency-Key`s + `Idempotency-Replay`? `idempotencyReplay=true` on same key + same body. Same body + new key seeded output `identical`. **Same key + same body replay `simulationId` + `idempotencyReplay=true`. Same key + different body `409 idempotency_conflict`.** Unseeded allowed. 

**Seeded sync + async + outputs preserved.** `SimulationResult` `numSimulations`, `timeHorizon`, `initialValue`, `finalValues p5/p10/p25/p50/p75/p90/p95`, `varDollar`, `cvarDollar`, `probabilityOfLoss`, `expectedFinalValue`, `pathsSample`. `historical`, `parametric`, `monte_carlo`. Sync `POST /api/v1/simulation/run`. `POST /api/v1/simulation/run`. `POST /api/v1/simulation/run`. 
- **historical, parametric, monte_carlo** risk outputs. monte_carlo **legacy historical fallback** per accepted checkpoint; no formula changes. 

**Risk history + limits + breach + outbox + audit + idempotency.**
- `risk_history`. `calculation_type`. `risk_metrics`. `simulation`. `method`. `historical`,`parametric`,`monte_carlo`. `status=completed`. `immutable`. 
- `risk_calculations`. `simulation_results`. 
- `RiskLimit`. `Phase4G VaR Cap`, `limitType=var`, `metric=varDollar`, `threshold=1`, `GreaterThan`, `severity=critical`, portfolio scope. 
- `risk_limit_breaches`. `RiskLimitBreach`. 
- `RiskLimitBreachedEvent`. `OutboxMessage`. `routing_key=risk.limit-breached`. `schema_version=1`. `MessageSerialization`. `MessageEnvelope`. `payload_hash`. `idempotency_key`. 
- `RiskLimitEvaluationConsumer`. `audit risk.limit.breached`, `risk.limit.breached.observed`, `risk.history.recorded`. `RiskLimitEvaluationService`. 

**Counters + no duplicates.** 
- `risk_limit_breaches` `count - count(DISTINCT(organization_id,idempotency_key))=0`. 
- `risk_history` `count - count(DISTINCT(organization_id,source_risk_calculation_id,calculation_type))=0`. 
- `outbox_messages`. `id`. `0`. 
- `simulation_jobs`. `(organization_id,idempotency_key)`. `0`. 
- `audit observed` no second `risk.limit.breached.observed`. 
- `Idempotency`. `simulation.create`, `simulation.process`, `risk.limit.breached.observed`. 
- **No duplicate `RiskCalculation`, `SimulationResult`, `Simulation`, `Risk`, `RiskHistory`, `RiskLimitBreach`, `RiskLimitBreachedEvent`, `Outbox`, `Audit`, `Idempotency`.** 
- `RiskCalculation` `SimulationResult`. `Risk`. 
- `RiskCalculation`. 

**Outbox + queue.** 
- `Outbox pending=0`, `retry=0`, `dead_lettered=3`, `expiredClaims=0`. `pending`. 
- `RiskLimitBreachedEvent` `published`. `RunMonteCarloSimulationCommand` `published`. `SimulationCompletedEvent` `dead_lettered` + `attempt_count`. **Finding.** 
- Publish lag `RiskLimitBreachedEvent`. `avg 999ms max 1891ms`. `RunMonteCarloSimulationCommand`. `avg 583ms max 764ms`. 
- Queue `portfolio-risk.simulation`. `messages=0 consumers=1`. `portfolio-risk.risk-limits`. `messages=0 consumers=1`. `portfolio-risk.commands.dlq`. `0`. `portfolio-risk.events.dlq`. `eventsDlqDepth`; poison `1`, else `0`. 
- RabbitMQ exchanges `portfolio-risk.commands`, `portfolio-risk.events`, `portfolio-risk.commands.dlx`, `portfolio-risk.events.dlx`. Bindings `simulation.run-monte-carlo`, `risk.limit-breached`; DLQ `#`. `simulation.completed`. **ABSENT in `DeclareTopologyAsync`.** `RabbitMqContracts.RoutingSimulationCompleted="simulation.completed"`. And `SimulationCompletedEvent`. Since RabbitMQ `mandatory=true`, unrouted `SimulationCompletedEvent`. `PublishAsync`. `RetryableMessageException`. `MarkFailedAsync`. `dead_lettered`. Original Phase4E known limitation. 
- `x-death`. 

**Retry metrics.** 
- `SimulationJobStatus.Retrying`. `SimulationJob.MarkFailed(retryable && AttemptCount<MaxAttempts)`. `RetryableMessageException`. Backoff `RetryPolicy`. 
- `RetryPolicy`. `MaxAttempts=3`, `InitialDelayMilliseconds=500`, `MaxDelayMilliseconds=30000`, `BackoffMultiplier=2`. `GetDelay(1)=500ms`, `GetDelay(2)=1000ms`, `GetDelay(3)=2000ms`. Bound. 
- `retrying`. 
- `RiskMonitoringMetrics`. 

**Cache.** `CacheHit`, `CacheMiss`. `portfolio_risk_cache_hits_total`, `portfolio_risk_cache_misses_total`. `operation`,`result`,`key_type`. `key_type=risk|simulation|market_data|other`. **No cache key in metric tags/logs.** Repeated identical `historical` request output `IDENTICAL`. Redis `portfolio-risk:v1`, `cache-index`. `REDIS_URL`. Cache hit/miss + `Cache`. **Numeric hit/miss ratio not emitted to an attached OTEL exporter in scratch Compose; no exporter configured**. Metric names + unit tests + repeated `IDENTICAL` + Redis keys verified. No key content inspection. 

## Known observation findings
1. `SimulationCompletedEvent`. 
2. FastAPI rollback async + Phase4E mismatch. 
3. No OTEL exporter in Compose to print numeric cache + metric values; instrumentation verified + live `MeterListener` in Phase4E + safe tag scans. 
4. FastAPI no app-level auth in checkout; requirement `Authorization` sent + FastAPI would accept; no JWT verified in FastAPI. But my `GET`. Cannot claim FastAPI JWT verification. 
5. Pre-existing repo-wide Jest failures. 
6. Fresh `dotnet restore` `NU1903`. `Microsoft.Bcl.Cryptography`. `10.0.16`. 
7. Host `5432`. 

See `docs/architecture/phase4g-rollback-validation-report.md`. 

---

## Phase 4H correction (post-observation remediation)

1. **`SimulationCompletedEvent`. Fixed.** Phase4G `dead_lettered`. Phase4H chooses Option A. `portfolio-risk.simulation-completed`. `simulation.completed`. `SimulationCompletedEventConsumer`. `simulation.completed.observed`. `simulation.completed.observed:{simulationJobId}:{messageId}`. Historical `dead_lettered`. New async verification `SimulationCompletedEvent`. `published`. No unexpected DLQ growth. 

2. **Rollback capability matrix** `docs/architecture/rollback-capability-matrix.md`. **FastAPI authorization parity**. FastAPI no JWT. **Ports** `5432`. `15432`. 

3. **Observability.** `portfolio_risk_cache_hits_total`. `portfolio_risk_cache_misses_total`. `portfolio_risk_outbox_pending`. `portfolio_risk_outbox_publish_lag_ms`. `portfolio_risk_rabbitmq_queue_depth`. `portfolio_risk_rabbitmq_queue_depths`. Queues `simulation`. `simulation_completed`. `risk_limit`. `commands_dlq`. `events_dlq`. `simulation`. `risk_limit`. `simulation`. `simulation`. Safe `key_type`. No tenant. 
