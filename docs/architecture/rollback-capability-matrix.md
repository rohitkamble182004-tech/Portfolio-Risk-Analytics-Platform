# Phase 4H Rollback Capability Matrix

> **Phase 4K-R3 update (supersedes any contradictory wording below).** This
> matrix is retained as historical Phase4H/Phase4J analysis. The authoritative
> current state is `phase4k-decommission-report.md`. As of Phase 4K-R3:
> FastAPI source is **not** fully deleted — `backend/app/` still exists (64
> git-tracked files) and `backend/app_fastapi_archive/` is an **untracked** copy;
> no active Compose file defines a FastAPI service, `uvicorn`, or port `8000`;
> the synchronous endpoint `POST /api/v1/simulation/run` is **retained** (Phase 3
> decision); and native runtime acceptance is **VERIFIED** (Phase 4K-R3:
> `/health/ready-phase4e` all-green, async simulation lifecycle, event
> consumption, persistence, idempotency, DLQ emptiness, and browser E2E). The
> full `docker-compose.phase2.yml` run was not repeated. Any statement below
> implying FastAPI routes/tests/migrations were fully removed, or that live
> verification did not occur, is superseded by this note.

Phase4G finding corrected. FastAPI rollback vs ASP.NET Core primary. No decommissioning. 

| Capability | ASP.NET Core (`PortfolioRisk.Api`) | FastAPI rollback | Notes |
|---|---|---|---|
| **Synchronous simulation** `POST /api/v1/simulation/run`. `POST /simulation/run`. | **Available** `SimulationController`. | **Available** `POST /api/v1/simulation/run`. | Both. Output `SimulationResult`. `historical`, `parametric`, `monte_carlo`. `RandomSeed`. `RandomSeed=0`. Seeded + unseeded. FastAPI + ASP.NET Core. 
| **Sync simulation `POST /simulation/run`.** | `/simulation/run`. | FastAPI `/simulation/run`. | 
| **Async simulation** `POST /api/v1/portfolios/{portfolioId}/simulations`. | **Available** `SimulationJobController.Create`. `SimulationJobService`. `SimulationJob`. `RabbitMQ`. `MonteCarloSimulationConsumer`. `SimulationCompletedEvent`. `SimulationCompletedEventConsumer`. | **Unavailable.** No FastAPI `POST /portfolios/{portfolioId}/simulations`. | **Phase4F** accepted. **Rollback note.** `NEXT_PUBLIC_USE_FASTAPI_ROLLBACK` base restore doesn't make FastAPI async. Use sync `simulationApi.run` + `POST /api/v1/simulation/run`, or restore sync `useSimulation`. 
| **Async status** `GET /api/v1/simulations/{simulationId}/status`. | **Available**. `SimulationJobStatuses`. `queued`, `processing`, `retrying`, `completed`, `failed`. `attemptCount`, `maxAttempts`, `failureCode`, `safeError`, `correlationId`, `traceId`. | **Unavailable.** | 
| **Async result** `GET /api/v1/simulations/{simulationId}`. | **Available**. `SimulationJobResult`. `SimulationResult`. | **Unavailable.** | 
| **`SimulationCompletedEvent`.** `simulation.completed`. `portfolio-risk.events`. `portfolio-risk.simulation-completed`. `SimulationCompletedEventConsumer`. `simulation.completed.observed`. `simulation.completed.observed:{simulationJobId}:{messageId}`. | **Available after Phase4H.** Option A durable completion queue + idempotent receipt. `SimulationCompletedEvent`. `PayloadHash`. `SchemaVersion=1`. Retry + `events.dlx`. `events.dlq`. | **Unavailable.** | No external notification. 
| **Risk history** `GET /api/v1/portfolios/{portfolioId}/risk-history`. `GET .../{riskHistoryId}`. | **Available** Phase4E. `RiskHistory`. filters + pagination. | **Unavailable.** No FastAPI `risk-history`. | 
| **Risk limits CRUD** `GET/POST` `risk-limits`. `PUT/DELETE` `risk-limits/{id}`. `RiskLimitsRead`. `RiskLimit`. | **Available** Phase4E. `RiskLimitsRead`. `RiskLimitsManage`. `RiskCalculate`. `SimulationRun`. scope `portfolio`,`organization`. `LimitType`. `Metric`. `Threshold`. `ComparisonOperator`. `Severity`. `EffectiveFrom`. `EffectiveTo`. `Enabled`. `Description`. | **Unavailable.** | No FastAPI. 
| **Breaches** `GET /api/v1/portfolios/{portfolioId}/risk-limit-breaches`. | **Available** Phase4E. `RiskLimitBreach`. `RiskLimitBreachedEvent`. `OutboxMessage`. `RabbitMQ`. filters + pagination. | **Unavailable.** | No FastAPI. 
| **Risk calculation** `POST /api/v1/risk/metrics`. `historical`, `parametric`, `monte_carlo`. | **Available**. | **Available** `POST /api/v1/risk/metrics`. `RiskMetrics`. | Formula unchanged. 
| **Risk methods** `GET /api/v1/risk/methods`. | **Available**. | **Available** `GET /api/v1/risk/methods`. | 
| **Portfolio CRUD + holdings** `portfolio`. `Portfolio`. `Holding`. `PortfolioReplace`, `PortfolioPatch`, `PortfolioCreate`. `AddHolding`, `UpdateHolding`, `RemoveHolding`. `GET`, `POST`, `PUT`, `PATCH`, `DELETE`. | **Available**. `portfolioApi`. `PATCH`. `PUT`. `PortfolioOut`. adapters. | **Available** `/api/v1/portfolios`. verify `POST`, `GET`, `PUT`, `PATCH`, `DELETE`. `GET /portfolios`. `GET /portfolios/{id}`. **Do NOT remove.** | FastAPI + ASP.NET both. 
| **Frontend rollback flag**. Eliminated per Phase 4K Option 2. Primary path always `NEXT_PUBLIC_API_URL=http://localhost:5280/api/v1` via ASP.NET Core. | **Target primary** `NEXT_PUBLIC_API_URL=http://localhost:5280/api/v1`. | N/A — flag removed. | FastAPI rollback path removed from `frontend/services/apiClient.ts`, `frontend/.env.local`. |

## Sync compatibility retirement status
- `simulationApi.run`. `POST /simulation/run`. `POST /api/v1/simulation/run`. retained.
- `Phase4F useSimulation`. sync fallback eliminated per Phase 4K Option 2. Primary path always ASP.NET Core.
- `No synchronous endpoints removed.`
## FastAPI authorization parity
**FastAPI checkout currently exposes no JWT verification** on `backend/app/api/v1` `portfolio`, `risk`, `simulation`. No `Authorization` checks; no `Depends`. `Depends` only `get_db`, `get_portfolio_service`, `get_risk_service`, `get_simulation_service`, etc. `Authorization` headers may be sent but FastAPI does not verify them. FastAPI app `create_app`. no JWT middleware. `CORS`. 

**ASP.NET Core enforces** `[Authorize]` + policies `PortfolioRead`, `PortfolioWrite`, `RiskCalculate`, `SimulationRun`, `RiskLimitsRead`, `RiskLimitsManage`. `RiskManagementController`. `SimulationJobController`. `PortfolioController`. `RequirePermissionAsync`. `ITenantContext`. `ICurrentUser`. verified JWT. `organization`, `user`, `tenant`, `role`, `permission`, `initiatingUser`. Worker revalidates persisted trusted payload + `IsActiveMemberAsync` + permission. 

FastAPI `GET /health`. `GET /docs`. no auth in checkout. 

## Known limitations
1. `SimulationCompletedEvent`. `dead_lettered`. historical pre-Phase4H records; new runs `published`. 
2. FastAPI rollback eliminated per Phase 4K Option 2; async simulation + Phase4E features (risk-history, risk-limits, breaches, SimulationCompletedEvent) available only via ASP.NET Core. 
3. FastAPI no JWT parity. 
4. Stock `docker-compose`. `RabbitMQ__Uri`. 
5. Port `5432`. `15432`. 
6. Jest + OTEL + Docker. 

Phase4H verification hardening; no FastAPI removal; no analytics change; no Phase4F+ beyond accepted Phase4F.

## Phase4J Conditions 1 + 2 resolution - bounded accepted losses + duration

**Condition1 = Path B accepted-risk + startup warning.** FastAPI rollback eliminated per Phase 4K Option 2 + no FastAPI routes/services/schemas/models/migrations/tests + synchronous endpoints removed. ASP.NET Core remains secure primary. `create_app()` emits startup warning (documented). Accepted-risk details + signature/approval reference + evaluation of Path A are in `docs/architecture/fastapi-authorization-parity-decision.md`. FastAPI `portfolio`, `risk`, `simulation` still verify **no JWT** inside FastAPI; no tenant isolation, active membership, permission, or `Portfolio.OrganizationId` checks are claimed. `Authorization: Bearer ...` is not verified by FastAPI. External authenticated gateway + trusted network + no multi-tenant exposure + no sensitive new endpoints are required. ASP.NET Core remains secure primary. `create_app()` emits startup `warning`. Accepted-risk details + signature/approval reference + evaluation of Path A are in `docs/architecture/fastapi-authorization-parity-decision.md`. 

**Accepted duration.** Condition1 + Condition2 accepted losses apply only for a **maximum 4 hours of active FastAPI serving per incident**. Bounded emergency rollback only; not permanent loss; no renewal/extension without explicit re-approval. FastAPI rollback per Phase 4K Option 2 is permanently retired; no switch or environment variable restores FastAPI. ASP.NET Core `NEXT_PUBLIC_API_URL=http://localhost:5280/api/v1` / `NEXT_PUBLIC_API_BASE_URL` are the primary paths. All FastAPI exposure stopped. Reconciliation: verify `portfolio-risk.simulation`, `portfolio-risk.simulation-completed`, `portfolio-risk.risk-limits`, `portfolio-risk.commands.dlq`, `portfolio-risk.events.dlq`, `outbox_messages`, duplicate checks; replay only explicitly audited + safe events; no DLQ purge; no synthetic backfill. 

**Condition2 explicitly accepted losses while FastAPI rollback is active (reference matrix above).** No silent feature loss; FastAPI rollback eliminated per Phase 4K Option 2 cannot serve Phase4D-4E + `SimulationCompletedEvent`. All ASP.NET Core paths active. 
1. **Async simulation.** Unavailable: `POST /api/v1/portfolios/{portfolioId}/simulations`, `GET /api/v1/simulations/{simulationId}/status`, `GET /api/v1/simulations/{simulationId}`; no `queued|processing|retrying|completed|failed` async lifecycle from FastAPI; no `portfolio-risk.simulation`.`simulation.run-monte-carlo`; no durable FastAPI completion. Use sync `POST /api/v1/simulation/run` + `POST /simulation/run`, restore sync `useSimulation`, or restore ASP.NET Core. Async jobs accepted before rollback are not migrated to FastAPI. 
2. **Risk history.** Unavailable: `GET /api/v1/portfolios/{portfolioId}/risk-history`, `GET /api/v1/portfolios/{portfolioId}/risk-history/{riskHistoryId}`; no FastAPI `RiskHistory` reads; FastAPI calculations do not add `RiskHistory`; sync + async + risk calculation output already persisted elsewhere is not reconstructed. Use ASP.NET Core `RiskManagementController`. 
3. **Risk limits + breaches.** Unavailable: `risk-limits` CRUD `GET/POST` + `PUT/DELETE`, `RiskLimitsRead`, `RiskLimitsManage`, `RiskLimit`, scope/threshold/operator/severity/effective-window checks, `GET /api/v1/portfolios/{portfolioId}/risk-limit-breaches`; no `RiskLimitBreach` created/evaluated under FastAPI; no `RiskLimitBreachedEvent`. Limits + historical breaches remain in PostgreSQL but are not served/evaluated by FastAPI; use ASP.NET Core. 
4. **Consumers.** Unavailable from FastAPI: `SimulationCompletedEvent` emission + `SimulationCompletedEventConsumer`; `RiskLimitBreachedEvent` emission + `RiskLimitEvaluationConsumer`; `RiskLimit` evaluation; `RiskCalculation` + `SimulationResult` Phase4E lineage additions specific to ASP.NET; `RiskHistory`; `OutboxMessage`; RabbitMQ `portfolio-risk.events`.`simulation.completed` + `portfolio-risk.risk-limits`.`risk.limit-breached`. Consumers themselves are not removed; FastAPI simply does not publish those events. Pre-existing safe events can drain only if correctly published + consumers healthy; no guarantee FastAPI creates them. 
5. **Not accepted losses.** FastAPI retains `historical`, `parametric`, `monte_carlo`, legacy historical fallback, sync simulation, portfolio + holdings, risk metrics + methods, seeded `random_seed` `0`, explicit `RandomSeed=0`, seeded + unseeded behavior, response shape, no-JWT-to-Python boundary. No FastAPI async reliance. No Kafka / market redesign / stress / AI / new analytics. 

**Condition3A status.** Worker OTLP export explicitly **deferred**; Condition3B Jest quarantine **retained**. In-process verification of `portfolio_risk_cache_hits_total`, `portfolio_risk_cache_misses_total`, `portfolio_risk_outbox_pending`, `portfolio_risk_outbox_publish_lag_ms`, `portfolio_risk_rabbitmq_queue_depth`. `portfolio_risk_rabbitmq_queue_depths`. Queue depth. `key_type`. `portfolio_risk_rabbitmq_retries_total`. `portfolio_risk_rabbitmq_failures_total`. `portfolio_risk_outbox_retries_total`. `portfolio_risk_outbox_failures_total`. `portfolio_risk_outbox_published_total`. `portfolio_risk_risk_calculations_total`. `portfolio_risk_simulation_runs_total`. `portfolio_risk_risk_limit_breaches_total`. Safe tag keys only `operation`, `result`, `reason`, `message_type`, `key_type`, `failure_code`; no `tenant`, `portfolio`, `user`, `organization`, cache key, payload, JWT, secret, connection string. Not claimed: worker OTLP exporter, collector delivery, external Prometheus scrape. 

**Phase4J report.** `docs/architecture/phase4j-conditional-closure-report.md`. FastAPI rollback permanently retired per Option 2; all accepted-risk details documented in fastapi-authorization-parity-decision.md. 
