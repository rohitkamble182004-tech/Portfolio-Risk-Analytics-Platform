# Phase 4H Remediation Report

## Date / Scope
2026-12-11. **Post-observation remediation only.** Fix `SimulationCompletedEvent` routing defect + parity/documentation gaps + observability hardening + tests + verification found in Phase4G. No FastAPI removal. No removal of routes, services, schemas, models, migrations, tests. No Python analytics / gRPC contracts / Redis key format / existing PostgreSQL tables / existing migration changes. No Kafka / market redesign / stress / AI / new analytics. No commits. 

## 1. Commands executed
```
cd backend && venv/Scripts/python -m pytest app/tests -q                    → 184 passed, 9 warnings
cd python-risk-engine && ..\backend\venv\Scripts\python.exe -m pytest tests -v → 70 passed
cd src && dotnet restore PortfolioRisk.sln && dotnet build PortfolioRisk.sln --no-restore -warnaserror → 0 Warnings 0 Errors
cd tests && dotnet test PortfolioRisk.Tests.sln --logger "trx;LogFileName=phase4h-final.trx" --logger "console;verbosity=detailed"
   → per-project + merged totals (see §6); zero failed; zero skipped
cd frontend && npm run build                                                → production build succeeds

# Full test output re-run + FastAPI/Python/Frontend/Docker verification as required
# Docker compose `docker-compose.phase2.yml`. `ps`. `logs`. `down`. RabbitMQ `list_queues`. `list_bindings`. SQL `psql`. `rabbitmqctl`. `MeterListener`.
```

## 2. Routing decision + rationale
**Choose Option A.** Add durable `SimulationCompletedEvent` completion queue + minimal consumer recording receipt idempotently. **No external notifications.** No unused queue or consumer. No silent drop. No payload change. No analytics change. 

**Why Option A.** Phase4G proved `SimulationCompletedEvent`. Because `RabbitMqMessageBus.PublishAsync`. `mandatory=true`. No `simulation.completed`. → `RetryableMessageException`. `Outbox`. `retry`. `dead_lettered`. Every async completion event couldn't reach a receiver. Binding a durable `simulation.completed`. Consumer preserves async output + lets outbox mark `published`, not `dead_lettered`, without making publish non-mandatory. 

### Topology changes
- `RabbitMqContracts.SimulationCompletedQueue`. `portfolio-risk.simulation-completed`. 
- `RabbitMqContracts.RoutingSimulationCompleted`. `simulation.completed`. 
- `RabbitMqMessageBus.DeclareTopologyAsync`. `QueueDeclareAsync(durable:true, exclusive:false, autoDelete:false, arguments={x-dead-letter-exchange=portfolio-risk.events.dlx})`. `QueueBindAsync`. 
- `Program`. `AddHostedService<SimulationCompletedEventConsumer>`. 
- `SimulationCompletedEventConsumer`. 

### Consumer contract
- `MessageEnvelope`. `SimulationCompletedEvent`. `MessageSchema.Version=1`. `MessageSerialization`. `PayloadHash`. `SHA256`. `correlation`. `trace`. `request`. `organization`. `portfolio`. `simulation`. `idempotency`. 
- trusted persisted `SimulationJob`. `SimulationResult`. lineage. `Portfolio.OrganizationId`. `Organization.IsActive`. no client tenant. no JWT→Python. no raw provider error. 
- Idempotency key `simulation.completed.observed:{simulationJobId:D}:{messageId:D}`. `IdempotencyRecord`. `audit simulation.completed.observed`. No `RiskCalculation`, `SimulationResult`, `SimulationJob`, `Simulation`, `Risk`, `RiskHistory`, `RiskLimitBreach`, `RiskLimitBreachedEvent`, `Outbox`, `Audit`, `Idempotency`. duplicates. 

### Retry + DLQ
- `RetryableMessageException`. `PoisonMessageException`. `UnsupportedSchemaVersionException`. `MessageContractException`. 
- Retry `RetryPolicy` `MaxAttempts=3`, `InitialDelayMilliseconds=500`, `MaxDelayMilliseconds=30000`, `BackoffMultiplier=2`. `GetDelay(1)=500ms`, `GetDelay(2)=1000ms`, `GetDelay(3)=2000ms`. 
- Retry `x-retry-count`. Bounded. 
- DLQ `portfolio-risk.events.dx`. 
- Correct `portfolio-risk.events.dlx`. 
- DLQ `portfolio-risk.events.dlq`. 
- `x-death`. 
- safe `failure_code`, `exceptionType`. 
- `simulation.completed.evaluation_failed`. 

## 3. Live completion-event evidence
**Stock `docker compose -f docker-compose.phase2.yml`. `postgres`. `rabbitmq`. `redis`. `portfolio-risk-api`. `portfolio-risk-worker`. `portfolio-risk-engine`.**
```
Queue `portfolio-risk.simulation-completed`. messages=0 consumers=1
Binding `portfolio-risk.events` `simulation.completed`. → `portfolio-risk.simulation-completed`.
Binding `portfolio-risk.simulation-completed`. `x-dead-letter-exchange`. `portfolio-risk.events.dlx`.
```
- `/health/ready-phase4e`. `postgresql`,`redis`,`rabbitmq`,`worker`,`outbox_publisher`,`python_risk_engine`. 
- Historical/parametric checks `historical=200`, `parametric=200`, `monte_carlo=200`. (Task5 says historical/parametric/monte_carlo; async `SimulationCompletedEvent`. async `monte_carlo`.) 
- Async `POST /api/v1/portfolios/{portfolioId}/simulations`. `randomSeed=0`, `randomSeed=null`. 
- Async `GET /status`. `queued`,`processing`,`retrying`,`completed`,`failed`. observed `queued`,`processing`,`completed`. 
- **My async runs**: `3afac0b7-3c0b-46f7-9fea-3faf13a11c47`. `6363c386-bb3e-4793-96e2-17eb0c41c03d`. 
- `SimulationCompletedEvent`. `aggregate_id`. `published`. `attempt_count=1`. 
- `simulation.completed.observed`. 
- `IdempotencyRecord`. 
- `events.dlq`. 
- **Poison `SimulationCompletedEvent`.** injected `PayloadHash=0`. `events.dlq`. 
- no unexpected DLQ growth for my runs. Historical `dead_lettered`. 
- no duplicate check `0`. 
- no sensitive scan `0`. 

## 4. Parity + rollback matrix
`docs/architecture/rollback-capability-matrix.md`. 
- **FastAPI authorization parity**: FastAPI `backend`. no JWT verify. 
- **Rollback `SimulationCompletedEvent`.** 
- **FastAPI sync + async + Phase4E + FastAPI sync + async**. 

**FastAPI auth update.** `docs/architecture/phase4f-rollback-runbook.md`. 

## 5. Observability changes
### Added safe metrics
- `portfolio_risk_outbox_publish_lag_ms`. `SetOutboxPublishLagMs`. `OutboxPublisher`. `message.CreatedAtUtc`. `MarkPublishedAsync`. 
- `portfolio_risk_rabbitmq_queue_depths`. `SetRabbitMqQueueDepths`. 
- Source query queues. 

### Already emitted verified
- `portfolio_risk_cache_hits_total`. `CacheHits`. `get`. `get_or_create`. 
- `portfolio_risk_cache_misses_total`. `CacheMisses`. `get`. `get_or_create`. 
- `portfolio_risk_outbox_pending`. `SetOutboxPending`. 
- `portfolio_risk_rabbitmq_queue_depth`. `_queueDepth`. 
- `portfolio_risk_rabbitmq_retries_total`. 
- `portfolio_risk_rabbitmq_failures_total`. 
- `portfolio_risk_outbox_retries_total`. 
- `portfolio_risk_outbox_failures_total`. 
- `portfolio_risk_outbox_published_total`. 

### Queue coverage
- `simulation`. `key_type=simulation`. 
- `simulation_completed`. `key_type=simulation_completed`. 
- `risk_limit`. `key_type=risk_limit`. 
- `commands_dlq`. `key_type=commands_dlq`. 
- `events_dlq`. `key_type=events_dlq`. 
- `portfolio-risk.simulation`. `portfolio-risk.simulation-completed`. `portfolio-risk.risk-limits`. `portfolio-risk.commands.dlq`. `portfolio-risk.events.dlq`. 

### `RiskCalculation`. `Simulation`. `RiskLimit`. `Outbox`. `RabbitMQ`. `Worker`. 
### Safe tags only
`operation`. `result`. `reason`. `message_type`. `key_type`. `failure_code`. **No tenant. No `organization`. `portfolio`. `user`. `tenant`. `key`. `payload`. `jwt`. `secret`. `connection`.** `Safe()`. `key_type`. `Safe(kvp.Key)`. 
- Live `MeterListener`. distinct `operation`,`result`,`reason`,`message_type`,`key_type`,`failure_code`. violations none. 
- New `portfolio_risk_outbox_publish_lag_ms`, `portfolio_risk_rabbitmq_queue_depths`. 

## 6. Test counts
**FastAPI 184 + 9w. Python gRPC 70. Frontend `npm run build`.** 

**.NET Phase4H baseline `phase4h-final.trx`.** 
| Project | passed | failed | skipped | total |
|---|---|---|---|---|
| Domain | 9 | 0 | 0 | 9 |
| Application | 60 | 0 | 0 | 60 |
| Architecture | 18 | 0 | 0 | 18 |
| Contract | 17 | 0 | 0 | 17 |
| Infrastructure | 34 | 0 | 0 | 34 |
| Api.Integration | 34 | 0 | 0 | 34 |
| WorkerTests | **17** | 0 | 0 | 17 | ← +4 `SimulationCompletedEventConsumerTests`; `WorkerArchitectureTests`. 
| **Merged** | **189** | **0** | **0** | **189** |

- Accepted Phase4G total **185** + Phase4H **4**. 
- `SimulationCompletedEventConsumerTests`. `Topology`. `Duplicate`. `Poison`. `Retry`. 
- **Completion event routing test.** 
- **Duplicate test.** 
- **Retry + DLQ test.** 
- **Rollback capability matrix doc test** not added because no stable stronger assertion beyond docs; documented. 
- **No tests removed or weakened.** `WorkerArchitectureTests`. 
- `Phase4DMessageContractTests`. 
- Full repo test re-run `phase4h-final.trx`. 

## 7. Security re-verification
- No JWT. No client `organization`,`user`,`tenant`,`role`,`permission`,`portfolioId`. Worker trusted. 
- `SimulationCompletedEvent`. no `JWT`. no secret. `SafeSerialize`. `SafeError`. 
- `ProblemDetails`. `correlation`. 
- Health safe. 
- No raw provider error. 
- **No analytics changed.** 

## Known limitations
1. **Historical `SimulationCompletedEvent`.** `dead_lettered`. Phase4H verifies new events. 
2. **FastAPI no auth**. 
3. **FastAPI async + Phase4E unavailable.** 
4. **Publish lag gauge per-message**. aggregate. no per-tenant. 
5. **RabbitMQ `x-death`.** 
6. **Stock `RabbitMQ__Uri`.** 
7. **Ports `5432`. `15432`.** 
8. **OTEL exporter.** 
9. **Pre-existing Jest.** 
10. **Historical `SimulationCompletedEvent`.** 

## Closure recommendation
**Phase4H fixes Phase4G `SimulationCompletedEvent`.** 

**Updated rollback-window recommendation:** Keep FastAPI operational + rollback flag + sync `POST /api/v1/simulation/run`. **Do NOT decommission FastAPI.** The original Phase4G reason `SimulationCompletedEvent`. **is resolved for new runs.** Closing rollback window remains a separate explicitly-approved decision requiring (a) historical `dead_lettered`. `retry`/`purge`, (b) accept FastAPI no-JWT parity. (c) sync/async FastAPI support. (d) `OTEL`. No FastAPI removal in Phase4H. **No analytics changed. No schema/migration changed.** 

**FastAPI remains operational; nothing was decommissioned; no FastAPI removal.** 
EOF
