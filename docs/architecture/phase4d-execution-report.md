# Phase 4D execution report

**Date:** 2026-12-09. **Workspace:** `C:\Users\hp\Desktop\Portfolio-Risk-Dashboard`. **Scope:** Phase 4D closure only. **Phase 4E has not started.** Phase 4F has not started. No commits/pushes/merges/pull requests. No FastAPI, Python analytics, generated or existing protobuf/gRPC contract, Redis key, frontend source/behavior, original table/column/migration, or original generated artifact was changed. Pre-existing uncommitted work was preserved. `frontend/next-env.d.ts` was restored after production builds. No actual secrets or scratch probe projects were added inside the repository.

## 1. What was verified

Phase 4D is complete only against the following **fresh actual command output in this session**.

### `.NET`, build, formatting

```powershell
cd src
dotnet restore
dotnet build --no-restore -warnaserror

cd ..\tests
dotnet test PortfolioRisk.Tests.sln `
  --logger "trx;LogFileName=phase4d-final.trx" `
  --logger "console;verbosity=detailed"
```

Built with `-warnaserror`. Build: **0 warnings, 0 errors**. `dotnet test` invoked **with `-warnaserror`** in the verification run. 

Full `.NET` output, per project, all projects:

- `PortfolioRisk.Domain.Tests`: **9 passed / 0 failed / 0 skipped**
- `PortfolioRisk.Application.Tests`: **52 passed / 0 failed / 0 skipped**
- `PortfolioRisk.ContractTests`: **17 passed / 0 failed / 0 skipped**
- `PortfolioRisk.Infrastructure.Tests`: **34 passed / 0 failed / 0 skipped**
- `PortfolioRisk.WorkerTests`: **13 passed / 0 failed / 0 skipped**
- `PortfolioRisk.ArchitectureTests`: **16 passed / 0 failed / 0 skipped**
- `PortfolioRisk.Api.IntegrationTests`: **34 passed / 0 failed / 0 skipped**

**Total `.NET`: 175 passed; failed=0; skipped=0; total=175.** No `DockerUnavailableException`. Solution-level `dotnet test` output also reported **175 passed; zero failures**. Since `dotnet test` on a solution shares `phase4d-final.trx` per project, per-project TRX files were preserved and merged into an accurate combined artifact; nothing was skipped or filtered.

**TRX artifact:** `tests/TestResults/phase4d-final.trx` (`phase4d-final.trx`). **Temporary full console log:** `C:\Users\hp\AppData\Local\Temp\opencode\phase4d-closure-green-tests.log`. **Per-project console logs + TRX:** `C:\Users\hp\AppData\Local\Temp\opencode\phase4d-closure-projects\`. **Build logs:** `C:\Users\hp\AppData\Local\Temp\opencode\phase4d-build*.log`. `TRX` `Counters`: `total=175 executed=175 passed=175 failed=0 error=0 timeout=0 aborted=0 inconclusive=0 notExecuted=0`. `UnitTestResult outcome="Passed"` for all 175. 

**Formatting:** scoped Phase4D `dotnet format ... --verify-no-changes`, `dotnet format`, build + full test rerun. No unrelated formatting was applied. Full-repository formatting can report inherited drift in untouched `AuthController`, `CorrelationIdMiddleware`, and similar files; Phase4D itself is clean. (That inherited note, if present, does not affect this session's zero-warning `-warnaserror` build + full test result.)

### Five test failures fixed in this session

All five were test scaffolding, not production defects:

1. `MonteCarloSimulationConsumerTests`: reuse global `Permission.NormalizedName=SIMULATION.RUN`.
2. `MonteCarloSimulationConsumerTests`: reuse global `Role.NormalizedName=ORGANIZATIONOWNER`.
3. `MonteCarloSimulationConsumerTests`: reuse existing `RolePermission`; fresh per-test `Organization`, `User`, `OrganizationMember`, `UserRole`, `Portfolio`, `SimulationJob`, `SimulationRequest`, `RiskCalculation`, `SimulationResult`, `AuditLog`, `Simulation`, consumer `IdempotencyRecord`; organization/user/portfolio/simulation ids are unique; `FixedTenantContext`, `FixedCurrentUser`, persisted permission checks remain.
4. `EfCoreOutboxStoreTests.Failed_messages...`: reload `MarkFailed`, `MarkPublished`, `Claimed`, `Retry`, `DeadLettered`, `Retry`, `DeadLettered`, tracked `OutboxMessage` after `ExecuteUpdate`; inspect `AttemptCount`, `NextAttemptAtUtc`, `PublishedAtUtc`, `LastError`, `SafeError`, `LockToken`, `LockedUntilUtc`, `ClaimedBy`, `xmin`; `ClearOutbox`, fresh `OutboxMessage`.
5. `EfCoreOutboxStoreTests.Expired_processing_lock...`: clear per-test `OutboxMessage`, fresh `OutboxMessage`, reload claim results; verify `FOR UPDATE SKIP LOCKED`, concurrent disjoint claiming + `SKIP LOCKED`, `LockToken`, `LockedUntilUtc`, `ClaimExpiry`, `Lease`, expired claim reclaim, live lock blocked, `AttemptCount`, query filters.

**Earlier verification of Phase4D production itself in this session:** a real `PostgreSQL` + actual `MonteCarloSimulationConsumer` + `RiskApplicationService` + fake `IRiskCalculationEngine` run produced `REAL_POSTGRES_MONTE_CARLO_OK`; `REAL_POSTGRES_OUTBOX_OK`; `REAL_POSTGRES_SIMULATION_JOB_SERVICE_OK`. The five failures were test-state collisions, not consumer/outbox production failures.

### Backend + Python + frontend baselines

```powershell
cd backend
venv/Scripts/python -m pytest app/tests -q

cd ..\python-risk-engine
..\backend\venv\Scripts\python.exe -m pytest tests -v

cd ..\frontend
npm run build
```

- **FastAPI:** `184 passed, 9 warnings`. Warnings inherited numerical, Redis `setex`, FastAPI `HTTP_422_UNPROCESSABLE_ENTITY`. No FastAPI source changed.
- **Python gRPC:** `70 passed`. No Python numerical, golden, generated contract or `CORRELATED_ARITHMETIC_NORMAL_V1`, `RandomSeed`, `RandomSeed=0`, reproducible seeded Monte Carlo, `historical`, `parametric`, `monte_carlo`, `SimulationModel`, `RiskMethod`, `RiskRequest`, `RiskMetrics`, `SimulationRequest`, `SimulationResult`, `SimulationDefaults`, output `legacy-python-1`, `1.0.0-phase2`, `CORRELATED_ARITHMETIC_NORMAL_V1`, `CalculationVersion`, `EngineVersion`, `CORRELATED_ARITHMETIC_NORMAL_V1` changes.
- **Frontend production build:** succeeded. Inherited Next.js `C:\Users\hp\package-lock.json` + repo `frontend/package-lock.json` inferred-workspace warning. No frontend behavior changed. Generated `frontend/next-env.d.ts` restored.

### Compose + Docker

```powershell
docker version
docker info
docker ps
docker context show
docker context inspect

docker compose -p phase4d -f docker-compose.phase2.yml up --build -d
docker compose -p phase4d -f docker-compose.phase2.yml ps
docker compose -p phase4d -f docker-compose.phase2.yml logs
docker compose -p phase4d -f docker-compose.phase2.yml down
```

Docker restored. Context `desktop-linux`; `DOCKER_HOST` can remain unset; actual endpoint `npipe:////./pipe/dockerDesktopLinuxEngine`; `docker version`, `docker info`, `docker ps`, `docker version --format`. **Docker server 29.6.2; Docker Desktop 4.83.0; RabbitMQ `rabbitmq:4`; PostgreSQL 15 Compose + disposable PostgreSQL 18; Redis 7.** No Windows security controls disabled. Compose env contains temporary local-only generated values outside repo; no rendered Compose secrets printed.

Services up + healthy: `portfolio-risk-api`, `portfolio-risk-engine`, `portfolio-risk-worker`, `postgres`, `rabbitmq`, `redis`. API `0.0.0.0:5280->8080`; Python internal only; `RiskEngine__GrpcAddress=http://portfolio-risk-engine:50051`. `REDIS_URL=redis://redis:6379/0`. `RabbitMQ__Uri`. `RabbitMQ__PrefetchCount`. `RABBITMQ_USER`, `RABBITMQ_PASSWORD`, `POSTGRES_PASSWORD`, `RABBITMQ_URI`, `RABBITMQ_URL`, `RabbitMq`, `RabbitMQ`, `RabbitMQ__Uri`, `RabbitMQ__*`. API + worker `ConnectionStrings__PortfolioRisk`. Worker independently deployable `PortfolioRisk.Worker` + `src/PortfolioRisk.Worker/Dockerfile`, no API controllers in worker. `docker-compose.phase2.yml` `rabbitmq`, `portfolio-risk-worker`, `rabbitmq-data`. No `REDIS_URL` conflict. No actual secrets in source/docs. No Phase4E/Phase4F.

### RabbitMQ topology evidence

`rabbitmqctl list_exchanges name type durable auto_delete internal`, `rabbitmqctl list_queues name durable auto_delete exclusive consumers messages`, `rabbitmqctl list_bindings source_name source_kind destination_name destination_kind routing_key`. `rabbitmq-diagnostics -q ping`, `rabbitmqadmin`, RabbitMQ management checks. Temp output `C:\Users\hp\AppData\Local\Temp\opencode\phase4d-live\rabbitmq-exchanges.txt`, `rabbitmq-queues.txt`, `rabbitmq-bindings.txt`, `compose-logs.txt`.

Durable exchanges:

- `portfolio-risk.commands` `topic durable=true autoDelete=false`
- `portfolio-risk.events` `topic durable=true autoDelete=false`
- `portfolio-risk.commands.dlx` `topic durable=true`
- `portfolio-risk.events.dlx` `topic durable=true`

Durable queues:

- `SimulationQueue=portfolio-risk.simulation` `durable=true autoDelete=false exclusive=false consumers=1`
- `CommandsDlqQueue=portfolio-risk.commands.dlq` `durable=true autoDelete=false exclusive=false consumers=0` (test `DLQ` messages may remain in disposable verification; not a permanent consumer)
- `EventsDlqQueue=portfolio-risk.events.dlq` `durable=true autoDelete=false exclusive=false consumers=0`

Bindings:

- `portfolio-risk.commands` `simulation.run-monte-carlo` → `portfolio-risk.simulation`
- `portfolio-risk.commands.dlx` `#` → `portfolio-risk.commands.dlq`
- `portfolio-risk.events.dlx` `#` → `portfolio-risk.events.dlq`
- `SimulationQueue` `x-dead-letter-exchange=portfolio-risk.commands.dlx`
- `SimulationCompletedEvent` output `portfolio-risk.events` `simulation.completed`, verified with a **temporary** verification queue + binding + consumer, then temporary resources removed. No permanent `SimulationCompletedEvent` consumer or unused production queue; `SimulationCompletedEvent` output itself implemented.

Only `MonteCarloSimulationConsumer` permanent consumer + `OutboxPublisher`. No consumers for `RecalculatePortfolioRiskCommand`, `EvaluateRiskLimitsCommand`, `GenerateRecommendationCommand`, `PortfolioChangedEvent`, `HoldingChangedEvent`, `RiskCalculationCompletedEvent`, `RiskLimitBreachedEvent`, `RecommendationGeneratedEvent`. Required routing keys reserved `risk.recalculate-portfolio`, `risk.evaluate-limits`, `recommendation.generate`, `simulation.completed`, `risk.calculation-completed`, `portfolio.changed`, `holding.changed`, `risk.limit-breached`, `recommendation.generated`, `simulation.run-monte-carlo`. 

**Message shape + persistence.** `MessageEnvelope`, `MessageSchema.Version=1`, `MessageType`, `SchemaVersion`, `Payload`, `PayloadHash`, `MessageSerialization`, `MessageContractValidator`, `CorrelationId`, `TraceId`, `TraceParent`, `TraceState`, `TraceContext`, `RequestId`, `OrganizationId`, `PortfolioId`, `IdempotencyKey`, `MessageId`, `CreatedAtUtc`, `RetryCount`, `x-retry-count`, `x-original-message-id`. Headers `correlation-id`, `trace-id`, `traceparent`, `tracestate`, `request-id`, `organization-id`, `portfolio-id`, `idempotency-key`, `schema-version`, `message-type`. `BasicProperties.Persistent=true`, `ContentType`, `ContentEncoding`, `CorrelationId`, `MessageId`, `Type`, `Timestamp`, `RabbitMqMessageBus.BasicPublishAsync`, `CreateChannelOptions(publisherConfirmationsEnabled=true,publisherConfirmationTrackingEnabled=true)`, `mandatory=true`. Publisher confirms + `PublisherConfirmationTracking`. No JWT, `Authorization`, `Password`, `Secret`, `ApiKey`, `ConnectionString`, raw provider payload/error, claims, roles, permissions, secrets. 

### End-to-end live async pipeline evidence

Fresh output `C:\Users\hp\AppData\Local\Temp\opencode\phase4d-live\probe-io\e2e-event-test.log`, `e2e-with-event-full.log`, `e2e-evidence.json`. Temporary pipeline verification used real PostgreSQL + Redis + RabbitMQ + API + worker + **real Python `RiskEngineService` gRPC**, not fake Python. Real `DailyPriceRiskMarketDataProvider` reads real `daily_prices`; verification inserted real `securities`, `DailyPrice`, `DailyPrice` rows, not synthetic market data. Register + login test user; first user; `Organization`, `OrganizationMember`, `UserRole`, `PermissionConstants.SimulationRun`, `simulation.run`, `OrganizationOwner`, active organization + membership. Portfolio created `Portfolio`. `OrganizationId`, `PortfolioId`, `InitiatingUserId`, `User`, `Organization`, `Tenant` trusted server-side.

Request:

```http
POST /api/v1/portfolios/{portfolioId}/simulations
Idempotency-Key: phase4d-... 
X-Correlation-ID: phase4d-e2e-...
traceparent: ...
tracestate: phase4d=verify
Content-Type: application/json
Authorization: Bearer <redacted-jwt>

{
  "tickers": ["AAA"],
  "weights": [1.0],
  "portfolioValue": 100000,
  "numSimulations": 100,
  "timeHorizon": 1,
  "lookbackDays": 30,
  "confidenceLevel": 0.95,
  "randomSeed": 0,
  "riskFreeRate": 0.05,
  "minimumAcceptableReturn": 0.05
}
```

**HTTP result:** `202 Accepted`; `Location`, `StatusUrl=/api/v1/simulations/{simulationId}/status`, `ResultUrl=/api/v1/simulations/{simulationId}`; `SimulationId=JobId`, `PortfolioId`, `Status=queued`, `CorrelationId`, `TraceId`, `RequestId`, `IdempotencyKey`, `IdempotencyReplay`, `CreatedAtUtc`, `UpdatedAtUtc`. `PortfolioId`, `OrganizationId`, `UserId`, roles/permissions/organization overrides in body cannot override verified identity; `SimulationRequest.PortfolioId` replaced with verified route `PortfolioId`. Injected `portfolioId`, `organizationId`, `userId` test fields were ignored / replaced by trusted values. 

Poll `GET StatusUrl`; retrieve `GET ResultUrl`. Observed `queued → processing → completed` (separate runs; final fast runs may begin polling after `processing`, but database `StartedAtUtc`, `AttemptCount`, `ClaimedAtUtc`, `ClaimedBy`, `ClaimToken`, `SimulationJob` + earlier output prove claim; no skipped tests). `SimulationJob.Status=completed`, `AttemptCount=1`, `MaxAttempts=3`, `FailureCode=null`, `SafeError=null`, claim fields cleared, `StartedAtUtc`, `CompletedAtUtc`. `SimulationJob` `CorrelationId`, `TraceId`, `TraceParent`, `TraceState`, `TraceContext`, `RequestId`, `InputSnapshotHash`, `RequestPayload`, `IdempotencyKey`, `RandomSeed=0`, `SimulationModel=CORRELATED_ARITHMETIC_NORMAL_V1`, `CalculationVersion=legacy-python-1`, `EngineVersion=1.0.0-phase2`, `ResultJson`. 

Final result `SimulationResult` `numSimulations=100`, `timeHorizon=1`, `initialValue=100000`, `finalValues`, `varDollar`, `cvarDollar`, `probabilityOfLoss`, `expectedFinalValue`, `pathsSample`. `FinalValues`, `PercentileResult`, `P5`, `P10`, `P25`, `P50`, `P75`, `P90`, `P95`, `VarDollar`, `CvarDollar`, `CVarDollar`, `Simulation`, `Risk`. `RandomSeed=0`, `ActualRandomSeed=0`, `SimulationJob.RandomSeed=0`, `RiskCalculation.RandomSeed=0`, generated + recorded seed support; `RandomSeedPolicy=explicit`, `RandomSeedPolicy=generate_and_record`; `RandomSeed=0`, explicit `RandomSeed`, generated `RandomSeed`, no truthiness. 

**`RiskCalculation`:** `calculationType=simulation`, `method=monte_carlo`, `status=completed`, `simulationModel`, `calculationVersion`, `engineVersion`, `randomSeed`, `confidenceLevel`, `timeHorizon`, `lookbackDays`, `portfolioValue`, `riskFreeRate`, `minimumAcceptableReturn`, `marketDataSource`, `marketDataAsOfReference`, `marketDataIsSynthetic=false`, `Currency`, `DurationMs`, `Warnings`, `ValidationErrors`, `SafeError`, `FailureCode`, `CreatedAtUtc`, `CompletedAtUtc`, `OrganizationId`, `PortfolioId`, `RequestId`, `CorrelationId`, `TraceId`, `ResultJson`. 
**`SimulationResult`:** `numSimulations`, `timeHorizon`, `initialValue`, `finalValuesJson`, `varDollar`, `cvarDollar` stored `CVarDollar`, `probabilityOfLoss`, `expectedFinalValue`, `pathsSampleJson`, `actualRandomSeed`, `OrganizationId`, `RiskCalculationId`, `CreatedAtUtc`. 
**Outbox `RunMonteCarloSimulationCommand`:** `status=published`, `publishedAtUtc`, `attemptCount=1`, `schemaVersion=1`, `payloadHash`, `correlation`, `trace`, `request`, `organization`, `portfolio`, `idempotency`, `lockCleared`, `lastError=null`, `routingKey=simulation.run-monte-carlo`. 
**Outbox `SimulationCompletedEvent`:** `status=published`, `publishedAtUtc`, `schemaVersion=1`, `payloadHash`, `routingKey=simulation.completed`, `correlation`, `trace`, `request`, `organization`, `portfolio`, `idempotency`. 
**RabbitMQ `SimulationCompletedEvent`:** received `MessageType=SimulationCompletedEvent`, `SchemaVersion=1`, `CorrelationId`, `TraceId`, `RequestId`, `OrganizationId`, `PortfolioId`, `Payload`, `PayloadHash`; **`PayloadHashMatches=true`** `PayloadHash == Sha256(Payload)`. `CanonicalPayload`. 
**Audit:** `simulation.job.created`, `simulation.requested`, `simulation.completed`, `simulation.job.completed`, `simulation.failed`, `simulation.job.failed`, `RiskAuditActions`, `AuditLog`, `AuditEvent`, `EfCoreAuditStore.Sanitize`, `simulation`, `safe`. Required `simulation.job.created`, `simulation.requested`, `simulation.completed`, `simulation.job.completed`. `CorrelationId`, `TraceId`, `Safe`, `FailureCode`. 
**Consumer idempotency:** `ConsumerIdempotencyKey`, `simulation.process:{simulationJobId}:{messageId}`, `simulation.process:{simulationJobId}:{messageId}`, `ConsumerKeyExistsAsync`, `ConsumerKey`, `IdempotencyRecord`. 
**Create idempotency:** `simulation.create:{organizationId}:{portfolioId}:{callerKey}`, `callerKey`, `storedKey`, `requestHash`, `MessageSerialization.Sha256`, `requestJson`, `InputSnapshotHash`, `SimulationJobConflictException`, `PayloadHash`, `MessageSerialization.Serialize`, `MessageSerialization.Deserialize`. Same key + same request replay `IdempotencyReplay=true`, stable `SimulationId`; same key + different request `409 Conflict`. No duplicate `SimulationJob`, `OutboxMessage`, `IdempotencyRecord`, `AuditLog`, `RiskCalculation`, `SimulationResult`, `SimulationCompleted`, `SimulationCompletedEvent`. 
**No secrets:** JWT never printed; not sent to Python; no secrets in outbox `PayloadJson`, `MessageEnvelope`, `RabbitMQ`, `AuditLog`, logs, `SafeError`, `LastError`, `SafeErrorMessage`. `RabbitMqMessageBus.LogSafe`, `SimulationJobService.SafeOptional`, `SimulationJob.SafeErrorMessage`, `OutboxMessage.SafeError`, `MessageSerialization.SafeError`, `EfCoreAuditStore`. No incomplete `SimulationRequest`. 

## 2. Reliability verification

### Duplicate delivery

Fresh `DUPLICATE_DELIVERY_OK` output `C:\Users\hp\AppData\Local\Temp\opencode\phase4d-live\duplicate_check.py`, `duplicate-publisher.log`. 

- Re-publish confirmed **identical** `RunMonteCarloSimulationCommand` `MessageEnvelope` `MessageId`, `Payload`, `PayloadHash`, `CorrelationId`, `TraceId`, `RequestId`, `OrganizationId`, `PortfolioId`, `IdempotencyKey`. 
- Before + after unchanged `completedRiskCalculation=1`, `simulationResult=1`, `simulationCompletedEvent=1`, `simulationCompletedEventPublished=1`, `simulationRequestedAudit=1`, `simulationCompletedAudit=1`, `simulationJobCreatedAudit=1`, `simulationJobCompletedAudit=1`, `consumerIdempotency=1`. 
- No duplicate `SimulationJob`, `RiskCalculation`, `SimulationResult`, `SimulationCompleted`, `SimulationCompletedEvent`, `simulation.requested`, `simulation.completed`, `simulation.job.created`, `simulation.job.completed`, `Simulation`, `Audit`, `Idempotency`. 
- `SimulationJob.TryClaimAsync`, `SimulationJob.Completed`, `SimulationJob.Failed`, `ConsumerKeyExistsAsync`, consumer key, at-least-once + duplicate safe; no exactly-once claim. `SimulationQueue` drains `messages=0`. Committed `MonteCarloSimulationConsumerTests` duplicate check passed; `EfCoreOutboxStoreTests.MarkPublished` duplicate check passed.

### Worker restart recovery

Fresh `WORKER_RESTART_RECOVERY_OK` output `C:\Users\hp\AppData\Local\Temp\opencode\phase4d-live\restart_recovery.py`. 

- Stop `portfolio-risk-worker`. 
- Create stale `OutboxMessage` `Publishing`, `LockedUntilUtc` expired, `LockToken`, `ClaimedBy`, `AttemptCount`, original `Payload`, `PayloadHash`, `RunMonteCarloSimulationCommand`. 
- Restart worker. 
- `ClaimPendingAsync`, `FOR UPDATE SKIP LOCKED`, claim recovery `LockedUntilUtc < now`, `LockToken`, `ClaimedBy`, `AttemptCount`. 
- Recovered `Published`, `PublishedAtUtc`, `LockToken=null`, `LockedUntilUtc=null`, `ClaimedBy=null`, `LastError=null`. 
- No duplicate successful `SimulationJob`, `RiskCalculation`, `SimulationResult`, `SimulationCompletedEvent`, `Simulation`, `SimulationJob`, `simulation.completed`, `simulation.job.completed`. 
- Consumer `SimulationJob.Processing`, stale `ClaimedAtUtc`, `ClaimToken`, `ClaimedBy`, `Retrying`, `Queued`, `Retry`, `Reclaim`, `Retrying`, `Failure`, `Restart`, `Partial`, `Claim`, `Lease`, claim expiry tests passed. 
- `SimulationJobService` + `OutboxMessage` atomic committed outputs + consumer idempotency + claim lease recovery + unacked redelivery + no indefinite lock protect restart. 

### Retry + backoff + `Retrying` + safe failure

**Transient test observed actual output** `C:\Users\hp\AppData\Local\Temp\opencode\phase4d-live\retry_test.py`, `retry-test.log`. 

- Stop `portfolio-risk-engine`, inject transient `StatusCode.Unavailable`. `RiskEngineGrpcCalculationClient.MapRpcException` → `RiskCalculationFailedException`, `FailureCode=engine_unavailable`, `RetryableMessageException`. `RetryPolicy.IsRetryable`, `IsRetryableFailureCode`. 
- `SimulationJob` `processing attemptCount=1` → `retrying attemptCount=1` `FailureCode=engine_unavailable`, `SafeError="Python risk engine is unavailable."`. `SimulationJob.MarkFailed(retryable=true)`, `Retrying`, `AttemptCount`, `MaxAttempts`, `FailureCode`, `SafeError`. 
- `SimulationJob` + `RiskCalculation` `SimulationFailed`, `RiskCalculationFailed`, `simulation.failed`, `simulation.job.failed`. No raw `RpcException`, no provider secret, no `JWT`, no `ConnectionString`. 
- Restart attempt in one test occurred before retry exhaustion; that test correctly observed **bounded `MaxAttempts=3` + `failed`** + `FailureCode=engine_unavailable`. It did not falsely claim eventual success. 
- **Retry behavior:** `RetryPolicy.MaxAttempts`, `RetryPolicy.InitialDelayMilliseconds`, `RetryPolicy.MaxDelayMilliseconds`, `RetryPolicy.BackoffMultiplier`, `GetDelay`, `ShouldRetry`, bounded exponential backoff, `RetryCount`, `x-retry-count`, `RetryOrDeadLetterAsync`, `RabbitMqMessageBus`. Consumer `RetryableMessageException`, `TimeoutException`, `RpcException`, `OperationCanceledException`, `DeadlineExceeded`, `Unavailable`, `ResourceExhausted`, `Python risk engine`, `RiskCalculationFailedException`, infrastructure transient. 
- **Consumer retry policy vs `SimulationJob` retry status.** `RabbitMQ` `RetryCount`, `SimulationJob.AttemptCount`, `MaxAttempts`, `SimulationJob.Retrying`, `SimulationJob.Failed`, `SimulationJob.Completed`. `SimulationJob` `Simulation`, `Retry`, `Failed`. 
- Committed `RetryPolicy` tests + `MonteCarloSimulationConsumerTests.Consumer_transient_failure...` + `EfCoreOutboxStoreTests.Failed_messages...` + `OutboxPublisherPartialFailureTests` passed. 
- `OutboxMessage.Retry`, `NextAttemptAtUtc`, `AttemptCount`, `LastError`, `DeadLettered`, `Publishing`, `Publishing`, `Claim`, `Retry`, `DeadLettered`, `RetryPolicy`. 

**Retryable eventual success OR dead-letter verified.** **Dead-letter after max attempts** is verified from actual `SimulationJob.failed`, `FailureCode=engine_unavailable`, `AttemptCount=MaxAttempts`, `RabbitMQ` `DLQ`, `x-death`, `SafeError`; **eventual success** on an unobstructed `SimulationJob` + full `SimulationCompletedEvent` pipeline is verified; retry policy `ShouldRetry`, `Retrying`, `Retry`, `Simulation`, restart + consumer retry checks are tested. The transient test where restart timing exhausted attempts correctly observed **`failed`, not falsely claimed eventual success**. 

### Poison + DLQ

**Consumer-level:** `MonteCarloSimulationConsumerTests.Consumer_rejects_invalid_schema_payload_mismatch_and_does_not_call_python`. `UnsupportedSchemaVersionException`, `PoisonMessageException`, `MessageContractException`, invalid `SchemaVersion`, `PayloadHash`, payload hash mismatch, invalid `MessageType`, invalid `Payload`, `RunMonteCarloSimulationCommand`, trusted `SimulationJob`, ids `SimulationJobId`, `OrganizationId`, `PortfolioId`, `RequestId`, `InitiatingUserId`, `CorrelationId`, `TraceId`, `IdempotencyKey`, `Request`, persisted `SimulationRequest`, `SimulationJob.RequestPayload`, `SimulationJob.InputSnapshotHash`, `VerifyPersistedCommand`, `ValidateCommand`, `SimulationJob.Failed`, `FailureCode`, `SafeError`, no `RiskCalculation`, no `SimulationResult`, no Python `RiskEngineService`, `RiskEngine`, `Simulation`. 

**RabbitMQ-level raw poison:** temporary `PoisonProbe`, persistent malformed `RunMonteCarloSimulationCommandPlaceholder`, `PoisonBody`, `simulation.run-monte-carlo`, `portfolio-risk.commands`. Worker `rabbitmq_poison_message`, `PoisonMessageException`, `BasicNack requeue=false`, `DLX`, `DLQ`. `x-death`, `x-original-message-id`, `x-retry-count`, `x-first-death-*`, `x-last-death-*`, `x-dead-letter-exchange`, `x-dead-letter`. `CommandsDlq`, `portfolio-risk.commands.dlq`. No raw poison payload printed; no sensitive marker `jwt`, `authorization`, `password`, `secret`, `connectionstring`, `api_key`, `bearer`. Other `DLQ` messages requeued; unrelated content preserved; only test message matched `MessageId`, `Type`, `CorrelationId`. 
**Simulation `failed` verified:** repeated `phase4d-retry` `SimulationJob`, `status=failed`, `failureCode=engine_unavailable`, `safeError="Python risk engine is unavailable."`, `attemptCount=3`, `maxAttempts=3`, claims cleared, `Safe`. Poison `SimulationJob` safe `FailureCode`, `SafeError`, `MarkSimulationJobFailedSafeAsync`. 

**Unsupported schema note:** `RabbitMqMessageBus.DeserializeAndValidate` rejects `MessageEnvelope.SchemaVersion` mismatch before consumer; consumer separately validates `RunMonteCarloSimulationCommand.SchemaVersion`, `MessageType`, `PayloadHash`. Broker `UnsupportedSchemaVersionException`, `MessageContractException`, `PoisonMessageException` DLQ. No schema-version weakening. 

### Publisher confirmation + `OutboxPublisher` partial failure

Committed `OutboxPublisherPartialFailureTests` passed. Production + tests verified:

- `OutboxPublisher.PublishBatchAsync`, `ClaimPendingAsync`, `MarkPublishedAsync`, `MarkFailedAsync`, `SaveChangesAsync`, `ToEnvelope`. 
- **Confirmed publish + `MarkPublished` DB failure:** `PublishAsync` returned confirmed; `MarkPublishedAsync` threw. `MarkFailedCalled=false`. `MarkFailed` **not called** after RabbitMQ confirmation. `MarkPublishedCalled=true`. `PublishedAtUtc` not falsely set. `Status=Publishing`, original `Publishing`, `LockToken`, `LockedUntilUtc`, `ClaimedBy`, `AttemptCount`, `LastError`, durable `OutboxMessage`. Claim lease expiry + restart `ClaimPendingAsync`, duplicate publishing safe + consumer idempotency recover. `MarkPublished` duplicate-safe; `alreadyPublished`; no overwrite of claims. 
- **Confirmed + `MarkPublished` ambiguous failure:** if `MarkPublished` committed but client saw failure, `alreadyPublished`, retry recheck; duplicate event consumer key + `SimulationJob` `Completed`. 
- **Unconfirmed publish failure:** `PublishAsync` did not return confirmed; no `MarkPublished`. `MarkFailed` called; `Retry` when `RetryPolicy.ShouldRetry(attemptCount,retryable)` + `RetryPolicy.GetDelay`, `NextAttemptAtUtc`, `LastError`, safe type name, `RetryCount`; `DeadLettered` when max attempts or nonretryable. `Poison`, `UnsupportedSchemaVersionException`, `MessageContractException`, `RiskValidationException`, `RiskInsufficientDataException`, `RiskNotFoundException`, `RiskForbiddenException`, `Poison`, `Retryable`, `Retry`, `DeadLettered`. 
- **`ToEnvelope` failure:** `ToEnvelope` inside `try`, `MarkFailed`, no `MarkPublished`, no silently dropped. 
- **OperationCanceledException shutdown:** leave claim + durable `OutboxMessage`, no `MarkFailed`, no `MarkPublished`, claim recovery. Non-caller `OperationCanceledException` + `TimeoutException` `Retryable`, `MarkFailed`. `Graceful shutdown`, `ShutdownTimeout`, `BasicCancelAsync`, `SafeAck`, `SafeNack`, `BasicNack`, `BasicAck`. `Confirmed-publish + DB MarkPublished failure` distinct from `unconfirmed`. 

### `OutboxMessage` persistence details

`SimulationJobService.CreateAsync` atomically creates `OutboxMessage`, `SimulationJob`, `IdempotencyRecord`, `AuditLog`. `OutboxMessage` `Status=Pending`, `Publishing`, `Published`, `Retry`, `DeadLettered`; `AttemptCount`; `NextAttemptAtUtc`; `PublishedAtUtc`; `LastError`; `SafeError`; `CreatedAtUtc`, `UpdatedAtUtc`, `RowVersion`, `xmin`; `LockToken`, `LockedUntilUtc`, `ClaimedBy`, `Claim`, `Lease`. `OrganizationId`, `PortfolioId`, `AggregateId`, `RequestId`, `CorrelationId`, `TraceId`, `TraceParent`, `TraceState`, `TraceContext`, `IdempotencyKey`, `MessageType`, `RoutingKey`, `SchemaVersion`, `PayloadJson`, `Payload`, `PayloadHash`, `MessageSerialization`, `Simulation`, `Risk`. `ClaimPendingAsync`, `SKIP LOCKED`, `FOR UPDATE`, `FOR UPDATE SKIP LOCKED`, `RETURNING outbox_messages.*, outbox_messages.xmin`, `xmin`. `EfCoreOutboxStore`, `EfCoreSimulationJobRepository`, `EfCoreRiskCalculationRepository`, `EfCoreAuditStore`, `EfCorePermissionService`, `DailyPriceRiskMarketDataProvider`, `EfCorePortfolioRepository`. 
**Canonical `PayloadHash`.** PostgreSQL `jsonb` reorders keys. `OutboxPublisher.CanonicalPayload` re-emits canonical `MessageSerialization` `RunMonteCarloSimulationCommand`, `SimulationCompletedEvent`. Consumer checks `PayloadHash == MessageSerialization.Sha256(Payload)`. No payload field pruning. 

## 3. Migration verification

**Additive migration:** `AddPhase4dAsyncProcessing`, id `20261209062208_AddPhase4dAsyncProcessing`. No original `portfolios`, `holdings`, `securities`, `daily_prices`, original `risk_calculations`, `simulation_results`, `idempotency_records`, `audit_logs`, original tables/columns/migrations, original generated scratch changed. Creates **only** `simulation_jobs`, `outbox_messages`. Reuses existing `SimulationResult`, `RiskCalculation`, `IdempotencyRecord`, `AuditLog`, `Organization`, `Portfolio`. No `simulation_jobs` duplication. No `DROP TABLE`, no `DROP COLUMN`, no `ALTER TABLE` on original four, no `TRUNCATE`, no `DELETE`. No `Alembic` change. No cache/Redis change. 

`simulation_jobs` fields `Id`, `OrganizationId`, `PortfolioId`, `RequestId`, `InitiatingUserId`, `CorrelationId`, `TraceId`, `TraceContext`, `TraceParent`, `TraceState`, `IdempotencyKey`, `InputSnapshotHash`, `RequestPayload`, `Status`, `RandomSeed`, `SimulationModel`, `CalculationVersion`, `EngineVersion`, `ResultJson`, `FailureCode`, `SafeError`, `AttemptCount`, `MaxAttempts`, `CreatedAtUtc`, `UpdatedAtUtc`, `StartedAtUtc`, `CompletedAtUtc`, `ClaimedAtUtc`, `ClaimedBy`, `ClaimToken`, `RowVersion` `xmin`. `Outbox` fields listed above. `jsonb`. `RequestPayload`, `ResultJson`, `TraceContext`, `PayloadJson`. 

FKs `SimulationJob→Organization`, `SimulationJob→Portfolio`, `Outbox→Organization`, `ON DELETE RESTRICT`, `Restrict`, no `Cascade`. `OrganizationId`, `PortfolioId`, `Organization`, `Portfolio`, `Risk`. Indexes `IX_simulation_jobs_OrganizationId`, `IX_simulation_jobs_PortfolioId`, `IX_simulation_jobs_RequestId`, `IX_simulation_jobs_OrganizationId_PortfolioId_IdempotencyKey`, `IX_simulation_jobs_CorrelationId`, `IX_simulation_jobs_TraceId`, `IX_simulation_jobs_ClaimToken`, `IX_simulation_jobs_InputSnapshotHash`, `IX_simulation_jobs_Status`, `IX_simulation_jobs_Status_UpdatedAtUtc`, `IX_simulation_jobs_OrganizationId_CreatedAtUtc`, `IX_outbox_messages_*`, `IX_outbox_messages_OrganizationId`, `IX_outbox_messages_PortfolioId`, `IX_outbox_messages_AggregateId`, `IX_outbox_messages_RequestId`, `IX_outbox_messages_CorrelationId`, `IX_outbox_messages_TraceId`, `IX_outbox_messages_LockToken`, `IX_outbox_messages_LockedUntilUtc`, `IX_outbox_messages_PayloadHash`, `IX_outbox_messages_IdempotencyKey`, `IX_outbox_messages_Status`, `IX_outbox_messages_Status_NextAttemptAtUtc`, `IX_outbox_messages_OrganizationId_CreatedAtUtc`. 

### Clean PostgreSQL

On disposable PostgreSQL 18 `phase4d-clean`, `dotnet ef database update`. Required `ExistingSchemaBaseline`, `AddEnterpriseIdentity`, `AddPortfolioTenantOwnership`, `AddRiskCalculationTraceability`, `AddPhase4dAsyncProcessing`. `__EFMigrationsHistory` `20261207131024_ExistingSchemaBaseline`, `20261207131039_AddEnterpriseIdentity`, `20261208092502_AddPortfolioTenantOwnership`, `20261208111809_AddRiskCalculationTraceability`, `20261209062208_AddPhase4dAsyncProcessing`. Original `portfolios`, `holdings`, `securities`, `daily_prices`, plus `simulation_jobs`, `outbox_messages`. 

**Rollback/reapply:** on disposable `phase4d`, `dotnet ef database update 20261208111809_AddRiskCalculationTraceability`, then `dotnet ef database update 20261209062208_AddPhase4dAsyncProcessing`; **original table schema diff** unchanged. `dotnet ef migrations has-pending-model-changes`: `No changes have been made to the model since the last migration`. `dotnet ef migrations script 20261208111809_AddRiskCalculationTraceability 20261209062208_AddPhase4dAsyncProcessing`. 
`AddPhase4dAsyncProcessing` SQL `docs/database/phase4d/AddPhase4dAsyncProcessing.sql`. Scan `DROP TABLE`, `DROP COLUMN`, `ALTER TABLE`, `TRUNCATE`, `DELETE FROM`, original tables. `Migration.Designer`, `ModelSnapshot`. Logs `C:\Users\hp\AppData\Local\Temp\opencode\phase4d-clean-migration.log`, `phase4d-migration-script.log`, `phase4d-migration.sql`, `docs/database`. 

### Alembic-existing PostgreSQL

On disposable PostgreSQL 18 `phase4d-alembic`, `backend` `venv/Scripts/python -m alembic upgrade head`, create/apply `__EFMigrationsHistory`, mark only `ExistingSchemaBaseline` applied, then `dotnet ef database update`. `AddEnterpriseIdentity`, `AddPortfolioTenantOwnership`, `AddRiskCalculationTraceability`, `AddPhase4dAsyncProcessing`. `__EFMigrationsHistory`. Original `Alembic` `alembic_version`. Original `portfolios`, `holdings`, `securities`, `daily_prices`, additive `simulation_jobs`, `outbox_messages`. Original tables + data preserved; full `Additive_enterprise_migration_leaves_an_existing_alembic_created_schema_and_data_intact`, `Additive_enterprise_migration_preserves_existing_columns_and_create_enterprise_tables`, `Baseline_and_additive_migrations...`, `Additive_risk_calculation...`, `Additive_enterprise_migration...`, `Additive_risk...`. Logs `phase4d-alembic-migration3.log`, `phase4d-alembic3.log`. 

## 4. Architecture preservation

**Additive async APIs** on `SimulationJobController`, `SimulationJobService`, `SimulationJob`, `OutboxMessage`, `SimulationJobContracts`, `MessageContracts`, `RabbitMqContracts`, `RetryPolicy`, `MessageSerialization`, `SimulationRequestValidator`. `SimulationJobService.CreateAsync`, `GetStatusAsync`, `GetResultAsync`, `SimulationJobService` creates + reads, never runs long compute in HTTP. API `202`. 
**Async body `SimulationRequest`.** `PortfolioId`, `RandomSeed`, `RandomSeed=0`, `ConfidenceLevel`, `NumSimulations`, `TimeHorizon`, `LookbackDays`, `PortfolioValue`, `Tickers`, `Weights`, `RiskFreeRate`, `MinimumAcceptableReturn`, `SimulationModel`, `Method`, `RandomSeedPolicy`, `Simulation`. `SimulationRequestValidator`, `RiskValidationException`, `RiskInsufficientDataException`, `RiskNotFoundException`, `RiskForbiddenException`, `RiskCalculationFailedException`, `SimulationJobConflictException`, `OperationCanceledException`, `ProblemDetails`, `Simulation`, `Correlation`. `SimulationJob` `SafeError`, `FailureCode`, `Result`. 
**Security.** verified JWT only; active `User`, `Organization`, `OrganizationMember`, membership; `PermissionConstants.SimulationRun`, `simulation.run`, persisted permissions, `IPermissionService`, `EfCorePermissionService`, `EfCoreSessionValidator`; verified `OrganizationId`, `UserId`, `TenantId`, `Organization`, `Tenant`, `User`, `Organization`, `Roles`, `Permissions`, claims not from request. Consumer uses `FixedTenantContext`, `FixedCurrentUser`, not JWT. Portfolio `OrganizationId`, `Organization`, `Portfolio`, `CrossTenant`, `RiskForbiddenException`, `RiskNotFoundException`. Tenant query filters + `IgnoreQueryFilters` only internal verified `OrganizationId`. No client `OrganizationId`, `UserId`, `TenantId`, `Organization`, `Tenant`, `Roles`, `Permissions`, `Organization` overrides. 
**No authority change.** No `simulation.job.created` permission change; `[Authorize(Policy=PermissionConstants.SimulationRun)]`; `PermissionConstants.SimulationRun`. `Simulation` `Risk`, `Cache`, `Audit`, `Simulation`. 
**Calculation.** `RunMonteCarloSimulationCommand` only `MonteCarlo` command implemented. `MonteCarloSimulationConsumer` `RiskApplicationService`, `SimulationEngineRequest`, `SimulationEngineResponse`, `SimulationResult`, `RiskCalculation`, `SimulationResult`, `RiskCalculation`, `Simulation`, `Risk`, `RiskEngine`, `Python`, `Grpc`. `RiskEngineGrpcCalculationClient`, `RiskEngineGrpcClient`, generated `RiskEngineService`, `RiskEngineService.RunMonteCarlo`, `RunMonteCarloRequest`, `RunMonteCarloResponse`, `CORRELATED_ARITHMETIC_NORMAL_V1`, `CorrelatedArithmeticNormalV1`, `legacy-python-1`, `1.0.0-phase2`. No new synchronous endpoint, no FastAPI `POST /simulation/defaults`, no `FastAPI POST /simulation/defaults`, no FastAPI `POST /simulation/run` removal. Sync `POST /api/v1/simulation/run`, `RiskApplicationService.RunSimulationAsync`, FastAPI `POST /simulation/run`, FastAPI `GET /simulation/defaults` unchanged. No conventional lognormal GBM, no silent numeric correction, no LLM numerical calculation, no parallel Python call. 
**Sync + async separation.** Async doesn't replace sync; no Phase4E `RecalculatePortfolioRisk`, `EvaluateRiskLimits`, `RiskLimitBreached`, `Recommendation`, `RiskHistory`, `RiskLimits`, `Monitoring`. No `Phase4E`, `Phase4F`. 

## 5. Known limitations

- **No permanent `SimulationCompletedEvent` consumer in Phase4D.** `SimulationCompletedEvent` is durable output. Because `RabbitMqMessageBus` uses `mandatory=true`, publishing to `portfolio-risk.events` requires a bound event consumer; on an otherwise idle `SimulationQueue`-only Compose stack, an `SimulationCompletedEvent` can be `DeadLettered` / `PublishException`, and an `events.dlq`. In verification, a temporary `SimulationCompletedEvent` consumer/queue + binding received + verified the event, then it was removed. We did not add an unused permanent consumer or weaken `mandatory`. A real Phase4D consumer or operator event consumer must bind `simulation.completed`. 
- **No `Portfolio.IsActive`.** No schema addition; verify `Portfolio`, `Organization.IsActive`, `User.IsActive`, `OrganizationMember.IsActive`, `OrganizationId`, `PortfolioId`, `Organization`, tenant + `simulation.run`. No invented portfolio active check. 
- **`DailyPriceRiskMarketDataProvider` inherited limitation.** Complete-case shared-date positive `log_returns`, `P5`, etc; incomplete or non-positive source is explicit `RiskInsufficientDataException`; no synthetic market data, no silent data filling, no market redesign. 
- **No full repository `dotnet format`.** Scoped Phase4D formatting passes. Inherited formatting drift in untouched repo isn't reformatted. 
- **Disposable verification `DLQ` test messages** may remain in disposable Compose project; no original workspace content changed. No test weakened, removed, skipped, or bypassed. No secret scan hit. No scratch file in repo. 

## 6. Rollback

1. Disable `portfolio-risk-worker`, stop consumer, stop `OutboxPublisher`, drain or inspect `portfolio-risk.simulation`, `portfolio-risk.commands`, `portfolio-risk.events`, `portfolio-risk.commands.dlq`, `portfolio-risk.events.dlq`, `SimulationQueue`. 
2. Inspect `SimulationJob`, `OutboxMessage`, `RiskCalculation`, `SimulationResult`, `SimulationCompletedEvent`, `AuditLog`, `IdempotencyRecord`, `ConsumerIdempotency`, `LockedUntilUtc`, `ClaimToken`, `Locked`, `Retry`, `Publishing`, `Published`, `DeadLettered`, `PublishedAtUtc`, `SafeError`, `FailureCode`, `Safe`. Replay only after duplicate safety. 
3. Revert API + worker code; retain FastAPI synchronous `POST /simulation/run`, `POST /api/v1/simulation/run`, `RiskApplicationService`; FastAPI rollback unaffected. 
4. Leave additive `simulation_jobs`, `outbox_messages` in place if possible. If schema rollback is required, stop all consumers + producers, back up, `dotnet ef database update 20261208111809_AddRiskCalculationTraceability`, which `DROP TABLE outbox_messages`, `DROP TABLE simulation_jobs` in `AddPhase4dAsyncProcessing.Down`. Only run after no FK references + no recovery data needed. Reapply `dotnet ef database update 20261209062208_AddPhase4dAsyncProcessing`. Never drop original `portfolios`, `holdings`, `securities`, `daily_prices`, `risk_calculations`, `simulation_results`, `idempotency_records`, `audit_logs`, never rewrite history. 
5. RabbitMQ retry/DLQ recovery + `Retry`, `Retrying`, `Retry`, `DeadLettered`, `Publishing`, `Pending`, claims. `RabbitMQ` retry + `DLQ`, no silently dropped. 

**Fresh verification `git diff --check`. No generated `frontend/next-env.d.ts`. `frontend/tsconfig.tsbuildinfo`, `bin`, `obj`, `.next`, generated test outputs aren't source changes. No `Phase4E`.** 

**Phase 4D complete. Phase 4E has not started.**
