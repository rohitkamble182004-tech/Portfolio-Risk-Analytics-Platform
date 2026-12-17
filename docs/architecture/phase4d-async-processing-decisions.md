# Phase 4D async processing decisions

**Scope.** Phase 4D only. Phase 4E has not started. Phase 4F has not started. Preserve Phase4A/4B/4C + FastAPI + Python + frontend + generated contracts + original `RiskRequest`, `RiskMetrics`, `SimulationRequest`, `SimulationResult`, `SimulationDefaults`, `RiskMethod`, `SimulationModel`, `RandomSeed`, `RandomSeed=0`, `RandomSeed`, `Simulation`, `Risk`, `CORRELATED_ARITHMETIC_NORMAL_V1`, `legacy-python-1`, `historical`, `parametric`, `monte_carlo`, synchronous `POST /simulation/run`, `POST /api/v1/simulation/run`, `FastAPI`. No cache redesign, no Redis key change, no market redesign, no Kafka, no recommendations, no stress test, no Phase4E `RiskHistory` / `RiskLimits`, no `RecalculatePortfolioRiskCommand`, `EvaluateRiskLimitsCommand`, `GenerateRecommendationCommand`, `PortfolioChangedEvent`, `HoldingChangedEvent`, `RiskCalculationCompletedEvent`, `RiskLimitBreachedEvent`, `RecommendationGeneratedEvent`, no unwired `RiskCalculationCompletedEvent`. No commits/pushes/merges/reviews. No actual secrets. 

## 1. Architecture

```text
verified HTTP caller
  → SimulationJobController [simulation.run]
  → SimulationJobService
      → verified Organization / User / Membership + Portfolio + Portfolio.OrganizationId
      → trusted SimulationRequest + canonical requestJson + InputSnapshotHash
      → atomic PostgreSQL:
           SimulationJob + OutboxMessage + IdempotencyRecord + AuditLog(simulation.job.created)
  → OutboxPublisher [lease + FOR UPDATE SKIP LOCKED]
  → RabbitMqMessageBus [durable + persistent + confirmed + mandatory + routed]
      → portfolio-risk.commands
          simulation.run-monte-carlo
          → portfolio-risk.simulation
              → MonteCarloSimulationConsumer [recheck all + claim + idempotency]
                  → RiskApplicationService.RunSimulationAsync
                      → trusted DailyPriceRiskMarketDataProvider
                      → IRiskCalculationEngine=RiskEngineGrpcCalculationClient
                          → RiskEngineGrpcClient
                              → generated RiskEngineService.RunMonteCarlo
                                  → Python RiskEngineServicer.RunMonteCarlo
                                      → legacy-python-1 + CORRELATED_ARITHMETIC_NORMAL_V1
                  → RiskCalculation + SimulationResult
                  → simulation.requested + simulation.completed / simulation.failed
                  → SimulationJob.MarkCompleted / MarkFailed
                  → SimulationJob completion/failure audit + consumer idempotency
                  → SimulationCompletedEvent [portfolio-risk.events simulation.completed]
```

No API controller in `PortfolioRisk.Worker`; no `Phase4D` command runs long compute in HTTP. `SimulationJobService` create + status + result only. `RiskApplicationService.RunSimulationAsync` synchronous shared calculation pipeline remains. `SimulationJobService` doesn't replace synchronous output. `PortfolioRisk.Worker` independently deployable. `PortfolioRisk.Api`, `PortfolioRisk.Worker`, `PortfolioRisk.Infrastructure`, `PortfolioRisk.Domain`, `PortfolioRisk.Application`, `PortfolioRisk.RiskGrpc`, `RabbitMQ.Client`. 

## 2. API contracts

- `POST /api/v1/portfolios/{portfolioId}/simulations`, optional `Idempotency-Key`, `[Authorize(Policy=PermissionConstants.SimulationRun)]`, `202`, `Location=StatusUrl`. 
- `GET /api/v1/simulations/{simulationId}`. 
- `GET /api/v1/simulations/{simulationId}/status`. 
- `SimulationJobCreatedResponse`, `SimulationJobStatusResponse`, `SimulationJobResultResponse`. `SimulationJobResultResponse.Result` `SimulationResult`, `FailureCode`, `SafeError`, `SimulationJob`, `Status`, `CorrelationId`, `TraceId`, `RequestId`, `CreatedAtUtc`, `CompletedAtUtc`, `ResultUrl`. `SimulationJobStatusResponse` `AttemptCount`, `MaxAttempts`, `StartedAtUtc`, `CompletedAtUtc`, `FailureCode`, `SafeError`, `IdempotencyKey`. `SimulationJobCreatedResponse.SimulationId=JobId`, `PortfolioId`, `IdempotencyReplay`. 
- `SimulationRequest` incomplete rejected. `PortfolioId`, if sent, replaced with verified route `PortfolioId`. Validation unchanged `SimulationRequestValidator`, `RiskValidationException`, `ConfidenceLevel`, `NumSimulations`, `TimeHorizon`, `LookbackDays`, `PortfolioValue`, `Tickers`, `Weights`, `RandomSeed`, `RiskFreeRate`, `MinimumAcceptableReturn`, `SimulationModel`, `Confidence`, `numSimulations`, `num_simulations`, `timeHorizon`, `time_horizon`, `lookbackDays`, `lookback_days`, `portfolioValue`, `portfolio_value`, `randomSeed`, `confidenceLevel`, `riskFreeRate`, `minimumAcceptableReturn`, `RandomSeed=0`. No client `OrganizationId`, `UserId`, `TenantId`, `Organization`, `Tenant`, `User`, roles, permissions, organization/user override. 
- `SimulationJob.Status=queued`, `processing`, `retrying`, `completed`, `failed`. `SimulationJob` `CreatedAtUtc`, `UpdatedAtUtc`, `StartedAtUtc`, `CompletedAtUtc`, `ClaimedAtUtc`, `ClaimedBy`, `ClaimToken`, `AttemptCount`, `MaxAttempts`, `RowVersion`, `ResultJson`, `RequestPayload`, `RequestId`, `CorrelationId`, `TraceId`, `TraceContext`, `TraceParent`, `TraceState`, `InputSnapshotHash`, `RandomSeed`, `SimulationModel`, `CalculationVersion`, `EngineVersion`, `FailureCode`, `SafeError`, `OrganizationId`, `PortfolioId`, `InitiatingUserId`, `IdempotencyKey`. 
- `RiskValidationException`, `RiskInsufficientDataException`, `RiskNotFoundException`, `RiskForbiddenException`, `RiskCalculationFailedException`, `SimulationJobConflictException`, `OperationCanceledException`, `ProblemDetails`, `SimulationProblem`, `RiskProblemMapping`, `CorrelationIdMiddleware`, `CorrelationId`, `TraceId`, safe `SafeError`, `FailureCode`, `SimulationJobConflictException`. 
- `SimulationResult` `numSimulations`, `timeHorizon`, `initialValue`, `finalValues`, `varDollar`, `cvarDollar`, `probabilityOfLoss`, `expectedFinalValue`, `pathsSample`; `FinalValues`, `PercentileResult`, `P5`, `P10`, `P25`, `P50`, `P75`, `P90`, `P95`, `VarDollar`, `CvarDollar`, `CVarDollar`. `RiskCalculation` + `SimulationResult`, `ActualRandomSeed`, `RandomSeed`, `Simulation`. 

## 3. Trusted identity + tenant + permission

`ICurrentUser`, `ITenantContext`, verified JWT + verified claims + active session. `EfCoreSessionValidator` checks active `User`, active `Organization`, active `OrganizationMember`, security stamp, session. `EfCorePermissionService`, `IPermissionService.IsActiveMemberAsync`, `IPermissionService.HasPermissionAsync`, `PermissionConstants.SimulationRun`, `simulation.run`, persisted `Role`, `Permission`, `RolePermission`, `UserRole`. `OrganizationMember`, `OrganizationOwner`. `SimulationJobService.RequirePermissionAsync`. 
`portfolioRepository.FindAsync(portfolioId,organizationId)`, `Portfolio.OrganizationId == organizationId`, verified `OrganizationId`, `PortfolioId`, `Portfolio`, `Organization`, tenant, `RiskForbiddenException`, `RiskNotFoundException`. Consumer uses persisted `SimulationJob`, not `MessageEnvelope`, `RunMonteCarloSimulationCommand`, `SimulationRequest`, `Organization`, `Tenant`, `User`, `Role`, `Permission`, `Claims`, `JWT`, `SecurityStamp`. Consumer rechecks active organization + active user + active membership + `simulation.run`. Consumer rechecks `SimulationJob.OrganizationId`, `SimulationJob.PortfolioId`, `SimulationJob.InitiatingUserId`, `SimulationJob.RequestId`, `SimulationJob.CorrelationId`, `SimulationJob.TraceId`, `SimulationJob.IdempotencyKey`, `SimulationJob.RequestPayload`, `SimulationJob.InputSnapshotHash`, `SimulationJob.Status`, `SimulationJob.ClaimToken`, `SimulationJob.ClaimedAtUtc`, `SimulationJob.ClaimedBy`. 
**Consumer `SimulationRequest`.** `MessageSerialization.Deserialize<SimulationRequest>(job.RequestPayload)`, `request with PortfolioId=job.PortfolioId`, `SimulationRequestValidator.Validate`. `command.Request.PortfolioId`, `command.Request` can't expand trusted fields; `command.PortfolioId`, `command.OrganizationId`, `command.PortfolioId`, `command.InitiatingUserId`, `command.RequestId`, `command.CorrelationId`, `command.TraceId`, `command.IdempotencyKey`, `command.SchemaVersion`, `command.MessageType` must match persisted trusted `SimulationJob`. `PayloadHash`, `MessageSerialization.Sha256`. 
**No JWT/secrets.** No `OrganizationId`, `UserId`, `TenantId`, `Roles`, `Permissions`, `Organization`, `Tenant`, `User`, `Secret`, `Password`, `Token`, `JWT`, `Authorization`, `ConnectionString`, `ApiKey` forwarded. `RiskInputBase` `RequestId`, `CorrelationId`, `OrganizationId`, `PortfolioId`, `PortfolioValue`, `LookbackDays`, `RiskFreeRate`, `MinimumAcceptableReturn`, `MarketData`, `MarketDataSource`, `MarketDataAsOf`, `MarketDataIsSynthetic`, `PriceHistory`, `Holding`, `HoldingInput` are opaque numeric/tracing only; no JWT to Python. `RiskEngineGrpcClient.CreateMetadata` sends `x-correlation-id`, `x-request-id`, `traceparent`, `tracestate`, not JWT. No authorization based on `RiskInputBase.OrganizationId`. No client `OrganizationId`, `UserId`, `TenantId`. 

## 4. Simulation request + output invariants

- `SimulationModel=CORRELATED_ARITHMETIC_NORMAL_V1`. `Method=monte_carlo`. `CalculationVersion=legacy-python-1`. `EngineVersion`. `RandomSeedPolicy=explicit`, `RandomSeedPolicy=generate_and_record`. 
- `RandomSeed` int?; `RandomSeed=0`, explicit `RandomSeed`, generated `RandomSeed`, `RandomSeed` presence; `RandomSeed.HasValue`, `is not null`; no truthiness. `RiskEngineGrpcCalculationClient` `if (request.RandomSeed.HasValue) grpcRequest.RandomSeed=...`, `RandomSeed=0`. `RiskApplicationService`, `SimulationJobService`. 
- `RandomSeed` generated + recorded. `RiskApplicationService` `response.ActualRandomSeed`; `RiskCalculation.MarkCompleted(randomSeed:...)`; `SimulationResult.Create(actualRandomSeed:...)`; `SimulationJob.MarkCompleted(actualRandomSeed: calculation?.RandomSeed)`. `SimulationJob` explicit `RandomSeed=0`, `RandomSeed=0`, `RandomSeed` preserved. `SimulationResult` `ActualRandomSeed`, `RandomSeed`. `CalculationMetadata`. Reproducible seeded Monte Carlo. 
- `RandomSeed`, `ConfidenceLevel`, `NumSimulations`, `TimeHorizon`, `LookbackDays`, `PortfolioValue`, `RiskFreeRate`, `MinimumAcceptableReturn`, `Tickers`, `Weights`. `RandomSeed` `Simulation`. `SimulationDefaults`. 
- `RiskCalculation` `Simulation`, `Risk`, `RiskCalculation`, `Simulation`, `Correlation`, `Trace`, `Audit`, `Safe`, `Failure`, `Duration`, `Validation`, `Warning`. 
- `RiskCalculation` `Simulation`, `Risk`, `SimulationResult`. No output `OrganizationId` expansion. 

## 5. Atomic persistence + idempotency + audit

`SimulationJobService.CreateAsync`. `EfCoreSimulationJobRepository`. 
`Add`, `AddOutboxMessage`, `AddIdempotencyRecord`, `AddAudit`, `SaveChangesAsync`, `xmin`, `RowVersion`, `Organization`, `Portfolio`, `Risk`. 
One `SaveChangesAsync`; if `OutboxMessage`, `AuditLog`, `IdempotencyRecord`, `SimulationJob` insertion fails `SaveChangesAsync`, `DbUpdateException`, `SimulationJobConflictException`, PostgreSQL `23505`, `Payload`, `PayloadJson`, `PayloadHash`, `Correlation`, `Trace`, no event can be sent before source commits. Consumer output `RiskCalculation`, `SimulationResult`, `SimulationJob`, `SimulationCompletedEvent`, `simulation.job.completed`, consumer `IdempotencyRecord`, `AuditLog` saved only after `RiskApplicationService` succeeds. 
**Canonical.** `MessageSerialization.Serialize`, `MessageSerialization.Deserialize`, `MessageSerialization.Sha256`. `effectiveRequest`, `requestJson`, `requestHash`, `InputSnapshotHash`, `Payload`, `PayloadJson`, `PayloadHash`, `MessageId`, `RequestId`, `CorrelationId`, `TraceId`, `TraceContext`, `IdempotencyKey`, `SchemaVersion`, `MessageType`, `Correlation`, `Trace`. `RandomSeed`, `Simulation`, `Risk`. 
**Idempotency.** `IdempotencyRecord`. `callerKey`, `storedKey`, `simulation.create:{organizationId}:{portfolioId}:{callerKey}`. `Idempotency-Key`, server `Guid.NewGuid().ToString("N")`, trim, max 256, reject controls. `(OrganizationId,Key)`, `(OrganizationId,PortfolioId,IdempotencyKey)`. Same key + same `requestHash` replays; same key + different `requestHash` conflicts. `FindByIdempotencyKeyAsync`, `FindIdempotencyRecordAsync`, `FindIdempotencyRecord`, `StoredIdempotencyKey`, `NormalizeIdempotencyKey`, `EnsureMatchingIdempotency`. `RequestHash`, `ResponseSnapshotJson`, `Status`, `CreatedAtUtc`, `ExpiresAtUtc`. 
Consumer key `ConsumerIdempotencyKey`, `simulation.process:{simulationJobId}:{messageId}`. `RabbitMQ` redelivery + `x-retry-count`, `x-original-message-id`, `RetryCount`, at-least-once + duplicate-safe; **no exactly-once**. `SimulationJob.TryClaimAsync`, atomic claim + `ClaimToken`, `ClaimedAtUtc`, `ClaimedBy`, stale `Processing`, `Retrying`, `Queued`, `Retry`, `Lease`, `Reclaim`, `Restart`, `Partial`, `Consumer`. `SimulationJob.Completed`, `SimulationJob.Failed`. `ClaimPendingAsync`, `MarkPublished`, `MarkFailed`. 
**Audit.** `simulation.job.created`, `simulation.requested`, `simulation.completed`, `simulation.failed`, `simulation.job.completed`, `simulation.job.failed`. `RiskAuditActions`. `AuditEvent`, `AuditLog`, `EfCoreAuditStore.Sanitize`. `CorrelationId`, `TraceId`, `RequestId`, `OrganizationId`, `PortfolioId`, `ActorUserId`, `Simulation`, `Safe`. No secrets, raw JWT, raw payload, raw provider errors. 

## 6. Outbox + `SimulationJobService` + `SimulationCompletedEvent`

`OutboxMessage`. Status `pending`, `publishing`, `published`, `retry`, `dead_lettered`. `OutboxMessageStatuses`. `OutboxMessage.Create`, `OutboxMessage.MarkPublished`, `OutboxMessage.MarkFailed`. `AttemptCount`, `NextAttemptAtUtc`, `PublishedAtUtc`, `LastError`, `SafeError`, `LockToken`, `LockedUntilUtc`, `ClaimedBy`, `CreatedAtUtc`, `UpdatedAtUtc`. `PublishedAtUtc` only after RabbitMQ confirmed + `MarkPublished`. 
`OutboxPublisher`. `RabbitMqMessageBus`. `SimulationJobService`. `Outbox`. `RabbitMQ`. `Retry`. `RetryPolicy`. `RabbitMQ.Client`. 
**Retry.** `RetryPolicy.MaxAttempts`, `RetryPolicy.InitialDelayMilliseconds`, `RetryPolicy.MaxDelayMilliseconds`, `RetryPolicy.BackoffMultiplier`, `RetryPolicy.GetDelay`, `RetryPolicy.ShouldRetry`, `RetryPolicy.IsRetryable`, `RetryPolicy.IsRetryableFailureCode`. `MarkFailed` `Retry`, `DeadLettered`, `RetryPolicy`, `NextAttemptAtUtc`, `AttemptCount`, `LastError`, `SafeError`, `Retryable`, `Poison`. Consumer `RetryableMessageException`, `PoisonMessageException`, `UnsupportedSchemaVersionException`, `MessageContractException`, `RiskValidationException`, `RiskInsufficientDataException`, `RiskNotFoundException`, `RiskForbiddenException`, `RiskCalculationFailedException`, `TimeoutException`, `OperationCanceledException`, `RpcException`. 
**`SimulationCompletedEvent`.** `SimulationJobId`, `OrganizationId`, `PortfolioId`, `RequestId`, `InitiatingUserId`, `CorrelationId`, `TraceId`, `TraceParent`, `TraceState`, `IdempotencyKey`, `Result`, `CompletedAtUtc`, `SchemaVersion`, `MessageType`. `SimulationCompletedEvent`, `SimulationResult`. `SimulationCompleted`. `SimulationCompletedEvent` `payload`, `payloadJson`, `payloadHash`, `MessageSerialization`. 
**Only `SimulationCompletedEvent`.** `RunMonteCarloSimulationCommand`. No `SimulationCompletedEvent`, `RiskCalculationCompletedEvent`, etc duplicated. 

## 7. RabbitMQ + DLQ + shutdown + observability

- `RabbitMqContracts`. `CommandsExchange=portfolio-risk.commands`. `EventsExchange=portfolio-risk.events`. `CommandsDlqExchange=portfolio-risk.commands.dlx`. `EventsDlqExchange=portfolio-risk.events.dlx`. `CommandsDlqQueue=portfolio-risk.commands.dlq`. `EventsDlqQueue=portfolio-risk.events.dlq`. `SimulationQueue=portfolio-risk.simulation`. 
- `RoutingSimulationRunMonteCarlo=simulation.run-monte-carlo`. `RoutingSimulationCompleted=simulation.completed`. Reserved `RoutingRiskRecalculatePortfolio`, `RoutingRiskEvaluateLimits`, `RoutingRecommendationGenerate`, `RoutingRiskCalculationCompleted`, `RoutingPortfolioChanged`, `RoutingHoldingChanged`, `RoutingRiskLimitBreached`, `RoutingRecommendationGenerated`. 
- `RabbitMQ` `Uri`, `RabbitMQ__Uri`, `RabbitMQ`, `RabbitMq`, `RABBITMQ_URI`, `RABBITMQ_URL`, `RabbitMQ__PrefetchCount`, `RabbitMq`, `RabbitMQ`. `RabbitMQ__Uri`. `RabbitMq__MaxAttempts`, `RabbitMq__InitialDelayMilliseconds`, `RabbitMq__MaxDelayMilliseconds`, `RabbitMq__BackoffMultiplier`. `ConnectionFactory`, `AutomaticRecoveryEnabled`, `TopologyRecoveryEnabled`, `ClientProvidedName`. `Prefetch`, `BasicQosAsync`. `Retry`, `Backoff`. 
- `RabbitMqMessageBus.MeterName=PortfolioRisk.Async`. `portfolio_risk_outbox_published_total`, `portfolio_risk_outbox_retries_total`, `portfolio_risk_outbox_failures_total`, `portfolio_risk_rabbitmq_queue_depth`, `portfolio_risk_rabbitmq_retries_total`, `portfolio_risk_rabbitmq_failures_total`, `portfolio_risk_rabbitmq_processing_time_ms`. `PublishedMetric`, `RetriesMetric`, `FailuresMetric`, `QueueDepthMetric`, `ProcessingTimeMetric`, `Published`, `Retries`, `Failures`, `_queueDepth`, `_observedQueueDepth`. Safe tags. 
- `Graceful`. `HostOptions.ShutdownTimeout=30s`. `stoppingToken`. `BasicCancelAsync`, `BasicAck`, `BasicNack`, `SafeAck`, `SafeNack`, unacked redelivery. Confirmed publish + `MarkPublished` partial + `Publishing` lease. `Poison`, `DLQ`, `DLX`, `Safe`. 
- **`SimulationCompletedEvent` no permanent consumer**; `mandatory` requires an external event consumer bound to `simulation.completed`. Verified with temporary consumer. No unused permanent `SimulationCompletedEvent` consumer created. 

**Canonical payload.** PostgreSQL `jsonb`. `OutboxPublisher.CanonicalPayload`. Restore canonical `MessageSerialization` output `RunMonteCarloSimulationCommand`, `SimulationCompletedEvent`. `PayloadHash`. 

## 8. Persistence + migration + Compose + rollback

**Migration.** `AddPhase4dAsyncProcessing` `20261209062208_AddPhase4dAsyncProcessing`. Original `ExistingSchemaBaseline`, `AddEnterpriseIdentity`, `AddPortfolioTenantOwnership`, `AddRiskCalculationTraceability`, `AddPhase4dAsyncProcessing`. Original `portfolios`, `holdings`, `securities`, `daily_prices`, `risk_calculations`, `simulation_results`, `idempotency_records`, `audit_logs`. Only `simulation_jobs`, `outbox_messages`. `Restrict`. `jsonb`. `xmin`. `Migration.Designer`, `ModelSnapshot`. `docs/database/phase4d/AddPhase4dAsyncProcessing.sql`. 
**Compose.** `docker-compose.phase2.yml` `rabbitmq`, `rabbitmq:4`, `portfolio-risk-worker`, `RabbitMQ`, `RabbitMQ__Uri`, `RabbitMQ__PrefetchCount`, `RABBITMQ_USER`, `RABBITMQ_PASSWORD`, `RABBITMQ_URI`, `RABBITMQ_URL`, `REDIS_URL`, `POSTGRES_PASSWORD`, `PostgreSQL`, `RabbitMQ`, `Cache`. `rabbitmq-data`. `REDIS_URL`. 
**Rollback.** Stop producers + `MonteCarloSimulationConsumer`, drain + inspect `DLQ`, `Retry`, `Publishing`, `Published`, `Claimed`, `Outbox`, `SimulationJob`, consumer `Idempotency`. Revert worker/API; leave FastAPI rollback. `dotnet ef database update 20261208111809_AddRiskCalculationTraceability`; reapply `20261209062208`. Never drop original tables/columns. See `phase4d-execution-report.md`. 

## Fresh verification

See `phase4d-execution-report.md`. **Full `.NET` 175 passed; zero failed; zero skipped. FastAPI 184 passed, 9 warnings. Python 70 passed. Frontend build. RabbitMQ + e2e + reliability + migration. `phase4d-final.trx`. Phase 4E has not started.**
