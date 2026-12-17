# Current System Architecture (M0 baseline)

**Snapshot:** `wip/baseline` @ `6d058e9 green baseline` (2026-12-17).
This is a description of the code that exists today, not a target design. Diagrams use Mermaid.

---

## 1. System context

```mermaid
flowchart LR
  Browser["Browser / Next.js pages router<br/>frontend/pages/*"] -->|HTTPS /api/v1| Api["ASP.NET Core API<br/>src/PortfolioRisk.Api"]
  Api -->|EF Core + Npgsql| PG[("PostgreSQL<br/>portfolios, holdings, identity,<br/>risk history/limits, outbox, audit")]
  Api -->|StackExchange.Redis| Redis[("Redis<br/>portfolio-risk:v1:* cache")]
  Api -->|publish only| MQ[("RabbitMQ<br/>commands / events / DLQs")]
  Api -->|gRPC :50051 (internal)| Engine["Python risk engine<br/>python-risk-engine/app/grpc_server.py"]
  Worker["PortfolioRisk.Worker<br/>outbox publisher + consumers"] --> PG
  Worker --> MQ
  Worker -->|gRPC| Engine
  Engine --> Adapter["LegacyAnalyticsAdapter<br/>backend/app/analytics/*"]
  Legacy["FastAPI backend/app<br/>tracked, NOT deployed in Phase 4K"] -.->|not called by active stack| Api
```

Deployment wiring: `docker-compose.phase2.yml` defines `portfolio-risk-api`, `portfolio-risk-worker`, `portfolio-risk-engine` (internal only, no host ports), `postgres` (host 15432), `redis`, `rabbitmq`. All required credentials come from environment variables; no real secret is committed.

---

## 2. Request sequence: authenticated risk / portfolio flow

```mermaid
sequenceDiagram
  participant U as User (browser)
  participant F as Next.js frontend
  participant A as ASP.NET Core API
  participant J as JWT middleware + policies
  participant T as ITenantContext / ICurrentUser
  participant D as EF Core DbContext
  participant R as Redis
  participant G as Python gRPC engine

  U->>F: action (login, portfolio, risk)
  F->>A: /api/v1/auth/login (email, password)
  A->>D: verify user, lockout, rotate session
  D-->>A: user + roles/permissions
  A-->>F: access token (claims) + CSRF token, refresh token in HttpOnly cookie
  F->>A: /api/v1/... with Bearer + X-CSRF-Token
  A->>J: validate issuer/audience/signature/stamp/session
  J->>T: principal claims (sub, organization_id, role, permission)
  A->>D: tenant-filtered query (IsSystemContext false)
  A->>R: cache-aside read (tenant-scoped key)
  alt risk calculation cache miss
    A->>G: CalculateRisk / CalculateVolatilityMetrics / CalculateCovariance / CalculateDrawdown
    G-->>A: metrics (legacy analytics preserved)
    A->>D: persist RiskCalculation + history/audit; write cache
  end
  A-->>F: ProblemDetails on error / camelCase JSON on success
```

Long Monte Carlo runs use a different path: `POST /api/v1/portfolios/{id}/simulations` returns **202** with `simulationId`, `statusUrl` and `resultUrl`; `SimulationJob` + outbox row are committed in one transaction; the worker publishes `RunMonteCarloSimulationCommand`, consumes it, calls gRPC `RunMonteCarlo`, persists `SimulationResult`, and emits `SimulationCompletedEvent`. Seeded (`RandomSeed=0`) and unseeded runs are supported. `POST /api/v1/simulation/run` remains the synchronous compatibility shim.

---

## 3. Component inventory

| Component | Code | Responsibility | Notes |
|---|---|---|---|
| API composition root | `src/PortfolioRisk.Api/Program.cs` | Kestrel 1 MB body limit, structured JSON logging, ProblemDetails, DI, CORS allow-list, security headers, rate limiting, authN/authZ, health, OpenAPI, OTel | Production CORS fails closed; no wildcard + credentials |
| Auth endpoints | `src/PortfolioRisk.Api/Controllers/AuthController.cs` | `GET registration-status`, `POST register/login/refresh`, `POST logout/logout-all`, `GET me` | Refresh token in HttpOnly cookie; CSRF returned in JSON and cookie; response never includes raw refresh token |
| Portfolio endpoints | `PortfolioController.cs` | list/create/get/PUT/PATCH/DELETE + holdings add/patch/remove + `POST refresh` + `GET export` | `refresh` is explicitly unmarketed data refresh returning 501 from the application service; `export` is implemented CSV |
| Risk/simulation endpoints | `RiskOrchestrationController.cs` | `POST /risk/metrics`, `GET /risk/methods`, `POST /simulation/run`, `GET /simulation/defaults` | `JsonElement` parsing with snake/camel aliases; validated finite numbers |
| Risk management | `RiskManagementController.cs` | risk-history list/detail; risk-limits list/detail/create/update/delete; breach list | Scoped by portfolio id from route + claims, not request body |
| Async simulation | `SimulationJobController.cs` | `POST portfolios/{id}/simulations`, `GET simulations/{id}`, `GET simulations/{id}/status` | 202/queued/processing/completed/failed lifecycle |
| Application services | `src/PortfolioRisk.Application/*` | portfolio, risk orchestration, risk history/limits/breach evaluation, simulation jobs, cache policies, message contracts | No numeric formulas in C# |
| Domain | `src/PortfolioRisk.Domain/*` | `Portfolio`, `Holding`, `DailyPrice`, `RiskCalculation`, identity entities, risk history/limits, outbox/job entities | EF `xmin` concurrency tokens on mutable entities |
| Persistence | `PortfolioRiskDbContext.cs` + repositories + migrations | maps legacy tables and additive enterprise/risk schema; global tenant filters; audit/idempotency/outbox | Snapshot regenerated from generated Designer; no pending model changes |
| Security | `src/PortfolioRisk.Infrastructure/Security/*`, `Identity/*` | JWT signing/validation, ASP.NET Identity password hashing, hashed rotating refresh tokens, tenant context, current user, DB-backed permissions, session validator, invite service | Auth service implements register/login/refresh/logout/logout-all/me/status |
| Cache | `RedisCacheService`, `CacheKeyBuilder`, `CacheInvalidation` | versioned tenant-scoped risk cache and invalidation on portfolio mutation | `NoopCacheService` fallback when Redis not configured |
| Messaging | `RabbitMqMessageBus`, `EfCoreOutboxStore`, worker consumers | transactional outbox, command/event routing, bounded retry, DLQ, completion-event consumer | Topology and DLQ decisions recorded in Phase 4G/4H/4I docs |
| Python gRPC engine | `python-risk-engine/app/*` | gRPC servicers, input validation, legacy analytics adapter | Internal-only; health via gRPC health service and CalculateRisk probe |
| Frontend | `frontend/pages`, `hooks`, `services`, `components` | pages router UI calling axios `apiClient`, login/register pages, risk/limits/history/simulation/settings | Stress page still client-side mock; see FRONTEND_AUDIT.md |
| Legacy FastAPI | `backend/app/*` | original HTTP API and analytics source | Not deployed after Phase 4K; archive untracked; guard test exists |

---

## 4. Data topology (as migrated)

- **Preserved legacy tables** (Alembic baseline): `portfolios`, `holdings`, `securities`, `daily_prices`; additive `organization_id` on portfolios/holdings with bootstrap organization seeded by `20261208092502_AddPortfolioTenantOwnership`.
- **Identity/tenant**: `organizations`, `users`, `organization_members`, `roles`, `permissions`, `role_permissions`, `user_roles`, `refresh_tokens`, `audit_logs`, `idempotency_records`, `invites`.
- **Risk/async**: `risk_calculations`, `risk_history`, `risk_limits`, `risk_limit_breaches`, `simulation_jobs`, `simulation_results`, `outbox_messages`.
- **Tenant filter pattern**: `entity.HasQueryFilter(e => _tenantContext.IsSystemContext || e.OrganizationId == _tenantContext.OrganizationId)` on tenant-owned entities; identity tables such as `refresh_tokens`, `audit_logs`, `user_roles`, `organization_members`, `invites` are tenant filtered too; explicit `BeginSystemContext(reason, actorUserId)` used for auth bootstrap paths, and `IgnoreQueryFilters()` used in permission/session checks.
- **Money**: `numeric(18,4)`/`numeric(18,6)`/`numeric(18,8)` in EF; original Alembic column types preserved.

---

## 5. Health, observability and deployment facts

- Health endpoints: `/health/live`, `/health/ready`, `/health/startup`, `/health/ready-phase4e`, `/health/ready-full`, plus component aliases (`/health/db`, `/health/redis`, `/health/rabbitmq`, `/health/risk-engine`, `/health/worker`, `/health/outbox`, …) in `HealthCheckExtensions.cs`.
- Checks: PostgreSQL, Redis, RabbitMQ, worker, outbox publisher, and (feature-flagged) Python gRPC engine.
- OpenTelemetry extensions are registered from configuration (`OpenTelemetry__Endpoint`, `OpenTelemetry__ServiceName`); Phase 4H added safe metrics with bounded tag values (no PII/token tags).
- Correlation/trace propagation: `CorrelationIdMiddleware`, `Activity.Current?.TraceId`, `traceparent`/`tracestate` captured into `RiskRequestContext.TraceContext`; outbox/message contracts carry correlation and trace fields.
- Logs: JSON console with UTC timestamps and scopes; sensitive-data redaction middleware exists.

---

## 6. Architectural boundaries and constraints

1. **Python is the numeric authority.** No C# reimplementation of VaR/CVaR/Monte Carlo; golden parity tests exist in `python-risk-engine/tests/test_golden_parity.py` and legacy golden fixtures.
2. **Tenancy comes from verified claims only.** `IAuthenticationService.GetCurrentUserAsync(userId, organizationId)` cross-checks claims; `EfCoreSessionValidator` rejects wrong organization, stamp or session; `EfCorePermissionService` requires active membership and DB role/permission rows.
3. **No client-trusted tenant/user/role IDs** in register/login commands (`RegisterRequest` in `AuthController` deliberately excludes them).
4. **Additive schema only.** EF snapshot is generated; no hand edits. New schema must be added via `dotnet ef migrations add`.
5. **Legacy FastAPI remains only for rollback/archive.** Its authorization parity was accepted as risk in Phase 4J Path B; no JWT verification in `backend/app/api/v1`.
6. **AI is absent.** No provider/prompt/schema/audit code exists to date; M1+ must add it additively and feature-flagged.
