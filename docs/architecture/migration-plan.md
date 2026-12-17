# Migration Plan

**Strangler migration to ASP.NET Core + Python gRPC.** No removal/rename/rewrite of existing FastAPI, Python quantitative logic, frontend routes, or DB tables "to make it cleaner." Every phase: inspect, implement, **run actual build + tests, report results**; no claiming success without commands + output; no implementation begins until Phase 0 documents are complete (done). No silent financial change; known correctness issues in `financial-correctness-review.md` are tracked, not fixed ad hoc. 

**Repo-local rules carried forward:** async I/O + `CancellationToken`; UTC `DateTimeOffset`; `decimal` for persisted money; validation; `ProblemDetails`; stable error codes; correlation; structured logs; observability; idempotency; testability; versioned contracts; no secrets; tenant from verified claims; **calculation reproducibility; regression golden tests before any formula change.** 

---

## 0. Selected runtime & versioning

| Choice | Selection | Reason / verification |
|---|---|---|
| **.NET target** | **.NET 10 LTS**, `net10.0`, C# latest supported | Currently supported stable LTS; runtime **10.0.15** installed; verified `dotnet build` on `net10.0` template with installed SDK **11.0.100**; CI/production image `mcr.microsoft.com/dotnet/sdk:10.0` + `mcr.microsoft.com/dotnet/aspnet:10.0`. `dotnet test`. Local environment also has SDK 8.0.417 + runtime 8. **`src/global.json`: `version=10.0.100`, `rollForward=latestMajor`.** Actual Phase-2 builds/tests verified with installed local SDK 11.0.100 + runtime 10.0.15 and clean Docker SDK **10.0.404** + runtime **10.0.15**. |
| Frontend | **Next.js 16.2.6** currently installed; package allows `^16.2.4`; React 18.3; pages router retained | Build verified. No framework swap. |
| Python | Python **3.12**; FastAPI **0.111**; NumPy **1.26.4**; SciPy **1.13**; Pandas **2.2.2**; Pydantic **2.7** currently | Risk logic preserved; new `grpcio`,`grpcio-tools`,`protobuf`, `grpcio-health-checking`, `grpcio-reflection` (dev); pin compatible versions at implementation time; container reproducibility. |
| DB | **PostgreSQL 15** (compose baseline; target PG 16/17 LTS in production) | EF Core Npgsql + PostgreSQL; preserve existing. |
| Cache | **Redis 7** | cache only; not source of truth. |
| Queue | **RabbitMQ 3.12+** (or current LTS at implementation time); **management UI local** | durable. No Kafka. |
| Testing | **xUnit**, **FluentAssertions**, **NSubstitute** (or Moq consistently), `Microsoft.AspNetCore.Mvc.Testing`, **Testcontainers** PG/Redis/RabbitMQ, test gRPC server, NetArchTest or equivalent; Python `pytest`,`pytest-asyncio`,`grpc` test server; frontend **Jest + Testing Library**, contract tests | Fix baseline frontend infra. |
| API versioning | `/api/v1`; `Asp.Versioning.Http` (or `Asp.Versioning.Mvc`); legacy unversioned? currently FastAPI `/api/v1` | `/api/v1`; temporary `/api/v1` compatibility shims; FastAPI legacy retained. |
| OpenAPI | Swashbuckle or `Microsoft.AspNetCore.OpenApi`; generated protobuf for gRPC; OpenAPI snapshot | Dev + production per policy. |
| Observability | Serilog + **OpenTelemetry** `traces`,`metrics`,`logs`; ASP.NET + runtime + EF Core + HTTP + gRPC + RabbitMQ + Redis instrumentation; W3C propagation | `OTEL_*`; exporter (OTLP); no PII. |
| Recommendation AI | **Disabled/mock provider**; feature flag; provider abstraction | No external provider; no PII; strict JSON; audit; no trade execution. |

**Solution skeleton (Phase 2; not created in Phase 0):**
```
src/
  PortfolioRisk.Api/
  PortfolioRisk.Application/
  PortfolioRisk.Domain/
  PortfolioRisk.Infrastructure/
  PortfolioRisk.Contracts/
  PortfolioRisk.RiskGrpc/
  PortfolioRisk.Worker/
tests/
  PortfolioRisk.Domain.Tests/
  PortfolioRisk.Application.Tests/
  PortfolioRisk.Infrastructure.Tests/
  PortfolioRisk.Api.IntegrationTests/
  PortfolioRisk.ContractTests/
  PortfolioRisk.ArchitectureTests/
python-risk-engine/            # or reuse backend/ as legacy + new grpc server; NOT delete backend
  app/
  proto/                        
  tests/
  requirements.txt
  Dockerfile
contracts/proto/risk/v1/risk.proto
```
FastAPI lives in `backend/` today; **`python-risk-engine/` will reuse `backend/app/analytics`** (either `PYTHONPATH` reuse or a thin package importing `backend.app.analytics`; final packaging recorded; calculations unchanged). 

**Shared contract `contracts/proto/risk/v1/risk.proto`, package `risk.v1`, `option csharp_namespace="PortfolioRisk.RiskGrpc.V1"`.** 

---

## 1. Guiding invariants

1. **FastAPI not removed immediately.** Preserve endpoints where practical; ASP.NET Core `/api/v1/...` with **compatible response shapes**; **incremental frontend traffic routing**; Python numerical/risk logic retained; Python exposed via **gRPC**; **old HTTP risk endpoints removed only after compatibility + regression tests + E2E + rollback review.** 
2. **No blind replace/delete/rename/rewrite.** Keep `portfolios`,`holdings`,`securities`,`daily_prices`, all Python modules, frontend components, formulas, routes. Existing schema fields retained. 
3. **No financial-calculation change.** Baseline outputs captured in Phase 0 + committed golden fixtures. Any incorrect/ambiguous formula → issue doc; regression/golden test of *current* output; old + new recorded; explicit + **versioned** change. `CalculationVersion`, `EngineVersion`. 
4. **Secure defaults.** No secrets in source; no hardcoded credentials; no insecure production CORS; no browser refresh-token localStorage; **no client-selected tenant**; **no direct frontend→Python**; no JWT to Python; no PII in logs; production no synthetic market data; no `ENVIRONMENT=development`. 
5. **Contracts additive.** Keep `RiskMetrics`,`VaRResult`,`CVaRResult`,`PortfolioOut`,`HoldingOut`,`SimulationResult`, etc.; additive fields; **`api-compatibility.md`.** 
6. **Database additive.** `ALTER ADD`, new tables, backfill + `NOT NULL` in separate reviewed migrations; no in-place edit of applied Alembic revisions; no table drop; no rename; no reset; keep FastAPI + ASP.NET shared schema consistent; **EF Core migration history separate from Alembic; exactly one migration owner per phase.** 

---

## 2. API compatibility approach

See `docs/architecture/frontend-api-dependency-map.md`, `docs/api/api-compatibility.md` (Phase output). Summary:

- **Shape preservation:** ASP.NET returns camelCase JSON matching current `CaseConversionMiddleware` output; fields `id,name,description,currency,benchmark,holdings[],value,marketValue,pnl,returnPct,createdAt,updatedAt`; `holdings.avgCost`,`assetClass`,`currentPrice`,`marketValue`,`weight`,`gainLoss`,`gainLossPct`,`ticker`,`quantity`,`id`. `RiskMetrics` `varDollar`,`varPct`,`cvarDollar`,`cvarPct`,`confidenceLevel`,`timeHorizon`,`method`,`sharpeRatio`,`sortinoRatio`,`maxDrawdown`,`annualizedReturn`,`annualizedVolatility`,`beta`,`correlationMatrix`,`tickers`. `SimulationResult`. `PortfolioSummary` + `PortfolioCreateResponse`. 
- **Paths:** keep `POST /api/v1/portfolios`, `GET /api/v1/portfolios`, `GET /api/v1/portfolios/{id}`, `PUT`,`PATCH`,`DELETE`, `POST/PATCH/DELETE holdings`, `GET analytics`, `POST /api/v1/risk/metrics`, `GET /api/v1/risk/methods`, `POST /api/v1/simulation/run`, `GET /api/v1/simulation/defaults`, `GET /health`. Add `/api/v1` target endpoints + `/health/live`,`/health/ready`. 
- **Case conversion** only at boundary; target ASP.NET uses explicit JSON names; no arbitrary recursive key conversion unless legacy shim. 
- **Errors:** currently `{"detail": ...}` + FastAPI `{"detail":[ValidationError...]}` + `422`; `500 {"detail": "..."}` incl. leaked `str(exc)` in risk/sim routers! Target **ProblemDetails** `{type,title,status,detail,instance,traceId/correlationId,errorCode,errors}`; **must not leak internals**; choose compatibility flag `LEGACY_DETAIL_ERRORS` to emit `detail` mirror; `422`→`400` only behind versioned flag; preserve `422` on legacy shim. 
- **Content-Type** JSON; `DELETE portfolio` 204; `POST` portfolio 201; holdings return `PortfolioOut`; `remove holding` holding-not-found fix must not break reliance on current lenient 404 semantics (document). 
- **Semantics kept:** `portfolio_value`, `confidence_level∈[0.90,1.0)`, `time_horizon`, `lookback_days`, `method` `historical|parametric|monte_carlo`; `num_simulations`, `random_seed`, `portfolio_value`, `final_values`, `paths_sample`, `var_dollar`, `cvar_dollar`, `probability_of_loss`, `expected_final_value`, `initial_value`. `RiskService` formulas preserved. 
- **Additive target contracts:** `organizationId` (from claims, not input), `etag`, `version`, `calculationId`, `calculationVersion`, `engineVersion`, `requestId`, `correlationId`, `warnings`, `validationErrors`, `calculationDuration`, `currency`, `inputSnapshot`, `createdAt`. 
- **Contract tests:** baseline OpenAPI snapshot; **golden JSON recorded in Phase 0 + regression**; **frontend↔ASP.NET contract test**; **ASP.NET↔Python protobuf contract test**; **legacy FastAPI↔ASP.NET comparison test** on identical mocked prices + seed + tolerances (documented numerical tolerances; MC bit-for-bit on same NumPy + ordering; exact for deterministic; `1e-9`/`1e-6` per function); **case conversion tests**; **error shape tests**. 
- **Idempotency:** `Idempotency-Key` header + `IdempotencyRecord` for `POST` create/run (simulation, risk expensive, portfolio create, holding add, event trigger); scope `(organizationId, key, route, requestHash)`; replay returns prior result; in-progress → 409; expired TTL; no duplicate effects; safe POST retries. 
- **Concurrency:** `version`, `ETag`, `If-Match`; `xmin`/EF concurrency token; holding+portfolio optimistic concurrency; no lost updates. 
- **Pagination/sorting/filter:** `page`,`pageSize`,`sort`,`sortDirection`, safe allow-listed filters, `createdAt`,`name`,`status`,`organizationId` scoped, `total`,`items`; don't break list endpoint (array)—add `/v1` paged or optional params returning array when absent. 
- **Frontend cutover:** per-endpoint feature flag `FeatureFlags:Route:{name}=LegacyFastApi|AspNetCore`, env override; base URL; auth; contract test; manual verification; rollback flag. 

---

## 3. Feature flags

Names (config + env + per-tenant optional; not hardcoded secrets):
- `FeatureFlags__AspNetCorePortfolio`, `FeatureFlags__AspNetCoreRisk`, `FeatureFlags__AspNetCoreSimulation`, `FeatureFlags__AspNetCoreAuth`, `FeatureFlags__RiskGrpc`, `FeatureFlags__AsyncMonteCarlo`, `FeatureFlags__Outbox`, `FeatureFlags__RabbitMq`, `FeatureFlags__RedisCache`, `FeatureFlags__RiskHistory`, `FeatureFlags__RiskLimits`, `FeatureFlags__StressTesting`, `FeatureFlags__Recommendations`, `FeatureFlags__RecommendationAi`, `FeatureFlags__SyntheticMarketData` (**false production**), `FeatureFlags__LegacyCaseConversion`, `FeatureFlags__LegacyDetailErrors`. 
- Frontend `NEXT_PUBLIC_API_BASE_URL`, `NEXT_PUBLIC_FEATURE_ASPNET_*`. 
- Python `RISK_ENGINE_MODE=http-legacy|grpc`, `RISK_ENGINE_VERSION`, `CALCULATION_VERSION`. 
- Rollout per endpoint; sticky org; shadow-compare mode (call both, return legacy, log diff metrics; no double *side effects* for simulations/risk-limit unless dry-run); **no duplicate writes.** 

## 4. Rollback strategy (per phase)

- **Code:** revert deployable image; restore feature flag to `LegacyFastApi`; frontend base URL back; keep ASP.NET writes disabled; no deleted FastAPI. 
- **Database:** every migration has reviewed `Down`, but **prefer forward-fix**; additive columns/tables can remain; `NOT NULL` tightening done only after backfill + verification; **never destructive rollback**; drop added columns only if verified no writers + backup; restore PostgreSQL from backup for accidental destructive change; `alembic downgrade` + EF `migration remove`/`database update` per recorded evidence; `pg_dump`/`pg_restore`. 
- **Redis:** key namespace version bump; `SCAN`+delete only namespaced `portfolio-risk:v1` etc; no `FLUSHALL`; stale keys expire; legacy `risk:`/`sim:` keys left read-through or drained; rollback doesn't need cache (recompute). 
- **RabbitMQ:** stop publishers; drain or leave messages; **poison → DLQ**; versioned message contracts; `v1` queue names; don't delete queues with unacked messages; replay only idempotent consumers; **no duplicate application**; rollback worker leaves DB results idempotent. 
- **Risk:** restore `CalculationVersion` `legacy-python-v0`; don't silently recompute + overwrite history; immutable `RiskCalculation`. 
- **CI/CD:** previous image tag; `--no-cache`; migration checkpoint. 
- **Docs:** update `docs/migration`. 

## 5. Database migration strategy

1. **Audit first** (done in `database-inventory.md`). Preserve tables/fields. 
2. **Single migration owner.** Alembic currently at `a07d950d5d9c`. Phase 2 adds EF Core `__EFMigrationsHistory` only after baseline; **do not `dotnet ef database update` against DB with unknown Alembic state; verify `alembic current`.** Fresh dev DBs run Alembic `upgrade head`, then EF additive migrations. Existing production: snapshot + `alembic current` + dry-run + backup; staged. 
3. **Fix known Alembic issue in NEW migration, not edit history.** `a1b2c3d4e5f6`/`a07d950d5d9c` don't backfill `quantity`,`avg_cost`; populated DBs would already have failed. Check current production `alembic` state; if `a1b2c3d4e5f6` needs applying to populated DB, create **branch migration path** documented; backfill `avg_cost` (e.g. `COALESCE(avg_cost,0)`—**requires financial review; no invented values**); `quantity`. Since can't modify already-applied revisions, create new corrective migration only. 
4. **Additive enterprise schema (EF Core migration `AddEnterpriseFoundation`, then `AddPortfolioRisk`, `AddAsync`, `AddRiskLimits`, ...):**
   - `Organization`, `OrganizationMember`, `User`, `Role`, `Permission`, `UserRole`, `RolePermission`, `RefreshToken`, `PortfolioMember`, `Instrument`. 
   - `organization_id` on tenant-owned `portfolios`,`holdings`,`risk_calculations`,`risk_limits`,`stress_scenarios`,`simulation_jobs`,`audit_logs`,`outbox_messages`,`idempotency_records`,`portfolio_members`,`recommendations`. **Sequence:** add nullable `organization_id` + `user_id`; insert default `Organization` + `OrganizationMember` + assign owner `User`; backfill `organization_id`; verify `COUNT WHERE NULL=0`; add FK; set `NOT NULL`; index. **Default tenant backfill choice must be explicitly approved**; never `Guid.NewGuid` silently per row. 
   - `Portfolio.Currency` validate; `Portfolio.CreatedBy`,`UpdatedBy`,`CreatedAt`,`UpdatedAt`; `version`. 
   - **Money:** add `Decimal` fields alongside existing `Numeric` (already Numeric); don't convert binary `DailyPrice` floats in place without reviewed migration; don't alter `Numeric(18,4)`→higher precision silently. 
   - `RiskCalculation` + `RiskMetric`, `CalculationInputSnapshot`, `RequestHash`, `OrganizationId`, `PortfolioId`, `UserId`, `CorrelationId`, `RequestId`, `EngineVersion`, `CalculationVersion`, `ConfidenceLevel`, `TimeHorizon`, `LookbackDays`, `Method`, `PortfolioValue`, `Currency`, `RandomSeed`, `Warnings`, `ValidationErrors`, `CalculationDuration`, `CreatedAt`. 
   - `RiskLimit`, `StressScenario`, `SimulationJob`, `AuditLog`, `OutboxMessage`, `IdempotencyRecord`. 
   - **Indexes:** `OrganizationId`, `UserId`, `PortfolioId`, `CreatedAt`, `Status`, `RequestHash`; `(OrganizationId,PortfolioId,CreatedAt)`, `(OrganizationId,UserId)`, `(OrganizationId,PortfolioId,Status)`, `(OrganizationId,UserId,CreatedAt)`, `(OrganizationId,PortfolioId,Id)`, `(Ticker,Date)`, `(PortfolioId,Ticker)`, `(OrganizationId,Name)`, `Outbox(OccurredAt,ProcessedAt,RetryCount)`, `Outbox(MessageId) unique`, `Idempotency(OrganizationId,Key,Route) unique`, `RefreshToken(TokenHash) unique`, `RefreshToken(FamilyId)`, `RefreshToken(UserId)`, memberships uniques, `(RoleId,PermissionId)`, `(UserRole.UserId,UserRole.RoleId)`, `User.NormalizedEmail unique`, `Organization.Slug unique`. 
   - **Soft delete** only where justified + documented; default hard delete preserved. 
5. **`tenant-aware repository` + EF `HasQueryFilter`** on tenant-owned entities using `ICurrentTenant.OrganizationId`. Fail closed when no tenant. **Administrative `IgnoreQueryFilters` only in explicit audited tenant-bypass paths**; repository tests cross-tenant read/update/delete + relationship + raw query + `FindAsync` (query filters don't protect `Find` in all cases; verify) + concurrency. Consider **PostgreSQL RLS** optional layer; document GUC `app.current_organization_id`, policies, `FORCE ROW LEVEL SECURITY`, service-role bypass, migration privileges, trade-offs. 
6. **Optimistic concurrency:** EF `xmin` or `version`; `uint Version`, `ConcurrencyCheck`. 
7. **Migrations reviewed:** `dotnet ef migrations add`, `dotnet ef migrations script --idempotent`, `dotnet ef database update`, `alembic upgrade head`, `alembic downgrade`, `alembic check`; **no auto `Migrate()` in API multi-replica**; separate migration job/container; advisory lock; test `MigrationUp`,`MigrationDown`,`MigrationData`. 
8. **Snapshot reproducibility:** `RiskCalculation.InputSnapshot`, `MarketDataAsOf`, `MarketDataSource`, `PriceDataVersion`, `InputSnapshotVersion`, `Weights`, `Tickers`, `LookbackPrices`, `ReturnFrequency`, `Annualization`, `Currency`, `RiskFreeRate`, `MinimumAcceptableReturn`. 

## 6. Authentication / authorization migration

1. Add `User`, `Organization`, `OrganizationMember`, roles/permissions seeds; secure password hashing (ASP.NET Core Identity `PasswordHasher` or Argon2id if approved); no plaintext. 
2. **JWT access tokens** short expiry; issuer, audience, signing key validation; `kid`, key rotation readiness (multiple validation keys); clock skew; `sub`,`org`,`roles`,`permissions`,`jti`,`sid`,`iat`,`exp`,`nbf`; least privilege. 
3. **Refresh tokens:** random 256-bit; store **SHA-256 hash** (not raw); `FamilyId`, `TokenId`, `ParentTokenId`, `CreatedAt`, `ExpiresAt`, `RevokedAt`, `RevokedReason`, `ReplacedByTokenId`, `UserId`, `SessionId`, `IpAddress`? only if retention approved, `UserAgent`?; **rotation on use; revoke family on reuse; logout current + logout-all; revoke on password change; absolute + sliding expiry; short JWT.** 
4. Browser refresh token **`HttpOnly`,`Secure`,`SameSite=Strict|Lax`,`Path=/api/v1/auth`, no JS access**; **not localStorage**; `CSRF` token for unsafe cookie-auth requests (double-submit + per-session secret); `CORS` restricted `WithOrigins`, `AllowCredentials`, `WithMethods`, `WithHeaders`; no `*`. 
5. Policy-based permissions + role assignments; `ICurrentUser`,`ICurrentTenant`,`ICurrentOrganization`, `IPermissionService`; resource checks `PortfolioMember`, org membership, owner; tenant claims **not** from request body; organization selection only among verified memberships; admin `organization.manage` + audit + explicit tenant bypass. 
6. **Auth endpoints `/api/v1/auth`** `register`? `login`,`refresh`,`logout`,`logout-all`,`me`,`password`,`mfa` optional; **rate limits** `RateLimiting__Auth`, `Global`, `RiskCalculate`, `SimulationRun`; request size; ProblemDetails; no sensitive logs; correlation. 
7. Existing FastAPI remains unauthenticated during shadow mode; **cut over per endpoint only when ASP.NET auth ready**; never proxy ASP.NET `Authorization` into Python. 

## 7. Ordered phases

### Phase 1 — Audit and baseline (**completed in this phase**)
- Repository map (all listed files inspected; see report); **all Phase-0 documents**; `current-state`, `frontend-api-dependency-map`, `database-inventory`, `redis-inventory`, `risk-engine-inventory`, `architecture-mapping`, `migration-plan`, `financial-correctness-review`. 
- **Run current tests:** backend `cd backend && venv/Scripts/python -m pytest app/tests -q` → **155 passed, 9 warnings**. Frontend `npm test` → **fails: ts-node not installed**; equivalent external config baseline **41 failed / 25 passed**; `npx tsc --noEmit` app source ok, **test type errors**; `npm run build` **succeeded**; `npm run lint` **broken**. 
- **Capture baseline API behavior:** FastAPI `/openapi.json`, representative portfolio/risk/simulation request-response, error shapes, `simulation_defaults`, `risk_methods`. 
- **Capture baseline risk calculation golden outputs:** all analytics + service helpers on deterministic synthetic `sample_prices`, `weights`, `portfolio`, `seed`, confidence/horizon; baseline captured; **checked into repo** `backend/app/tests/golden/fixtures/risk_golden_baseline.json` + `backend/app/tests/golden/test_risk_golden_regression.py`. `venv/Scripts/python -m pytest app/tests/golden -q` → **29 passed.** Full backend `venv/Scripts/python -m pytest app/tests -q` → **184 passed** (155 baseline + 29 golden; run *with* new tests; original Phase-1 baseline was **155 passed**). 
- **DB:** read migrations/models; `alembic upgrade head` on **fresh scratch PostgreSQL 15** verified. 
- **Gate:** no implementation in Phase 0; all documents complete. 
### Phase 2 — Contracts and solution skeleton
- `docs` complete; `.NET 10` solution + projects; `src/global.json`,`src/Directory.Build.props`,`src/Directory.Packages.props`,`src/.editorconfig`. Phase-2 implementation records details in `phase2-contract-decisions.md`. **Actually created `contracts/proto/risk/v1/risk.proto`, `package risk.v1`.** Phase-2 gRPC methods `CalculateRisk`, `RunMonteCarlo`, `CalculateVolatilityMetrics`, `CalculateCovariance`, `CalculateDrawdown`, `CheckEngineHealth`. `RunStressTest`, `OptimizePortfolio`, `GenerateRecommendationFeatures` are excluded in Phase 2 and remain later-phase options only. 
- Python gRPC server wrapper retaining calculations; health `grpc.health.v1`, `CalculateRisk` probe + `Ping`? minimum health; `python-risk-engine` Docker. 
- Basic ASP.NET `/health`,`/health/live`,`/health/ready`,`/api/v1/ping`; correlation; ProblemDetails; versioning; OpenAPI. 
- **Golden tests committed.** 
- **Build + test gates:** `dotnet build -warnaserror`, `dotnet test`, `python -m pytest`, Python gRPC server starts, ASP.NET executes health/probe call against Python, **contract tests**, protobuf generation check. Existing frontend remains on FastAPI. 
- **Rollback:** flag off; FastAPI untouched. 
### Phase 3 — Foundation
- PostgreSQL EF Core `PortfolioRiskDbContext`; map existing + new tenant/user/org; `Decimal`, UTC, keys, indexes, concurrency; `RiskCalculation`,`OutboxMessage`,`AuditLog`,`RefreshToken`. 
- Tenant-aware repositories + query filters; `ICurrentUser`,`ICurrentTenant`. 
- JWT + refresh rotation; RBAC; audit; logging; correlation; OTel; ProblemDetails; Swagger; API versioning; health. 
- **Migrations additive.** 
- **Gates:** unit + integration + API tests; Testcontainers PG/Redis/RabbitMQ readiness if enabled; cross-tenant; refresh rotation/reuse; logout; permissions; `alembic` legacy still working; existing frontend still operational on FastAPI OR remains explicitly pointed to legacy. 
### Phase 4 — Portfolio migration
- `Portfolio`,`Holding`,`Instrument` repos + application services; `Create`,`Get`,`List`,`Update`,`Patch`,`Delete`, holdings `Add`,`Update`,`Remove`; `PortfolioMember`; org/tenant; `value`,`weight`,`version`, `holdings.avg_cost`,`quantity`,`asset_class`,`ticker`,`currency`, `Decimal`. 
- **Compatibility shims** for `PortfolioOut`,`HoldingOut`,`PortfolioSummary`,`PortfolioCreate`,`PortfolioCreateResponse`,`PortfolioPatch`,`PortfolioIn`,`HoldingIn`,`HoldingPatch`, `value`,`marketValue`,`pnl`,`returnPct`,`holdingCount`,`avgCost`,`assetClass`,`gainLoss`,`gainLossPct`,`currentPrice`. 
- `refreshPrices`, `exportCsv`, fix `PUT`, `PATCH`, holding-not-found, `GET analytics`, `GET list`, `POST create`, `DELETE`. 
- **Redis `portfolio:v1` cache** + invalidation after portfolio/holding; `AuditLog` + `Outbox` `PortfolioChangedEvent`,`HoldingChangedEvent`. 
- **Contract comparison tests old FastAPI vs ASP.NET** on same DB fixture; **cross-tenant read/write/modify/delete tests**; **validation**; **audit**; **concurrency**; **frontend contract**. 
- Feature-flag frontend `portfolio*` to ASP.NET per endpoint. 
### Phase 5 — Risk orchestration
- `CalculateRisk`; `CalculateVolatilityMetrics`; `CalculateCovariance`; `CalculateDrawdown`; `RiskCalculation` + `RiskMetric` + `RiskLimit`? risk-limits in Phase 7; history. 
- **Python only through gRPC**; ASP.NET validates; tenant; `RiskRequest`; snapshot; `portfolio_value`,`currency`,`confidence`,`time_horizon`,`lookback`,`method`,`weights`,`tickers`,`market data`; `calculationHash`. 
- `RiskCalculationRequest`,`RiskCalculationResult`, `RiskMethod` incl `monte_carlo` **mapping**: keep `monte_carlo` rejected OR `RunMonteCarlo`, **not historical mislabel**. `RiskMethod` `historical`,`parametric`,`monte_carlo`. `RISK_FREE_DAILY`. 
- Cache `portfolio-risk:v1`; **fix incomplete key**; invalidation. 
- **Golden regression tests** all existing risk metrics; error mapping `INVALID_ARGUMENT`,`FAILED_PRECONDITION`,`NOT_FOUND`,`RESOURCE_EXHAUSTED`,`DEADLINE_EXCEEDED`,`INTERNAL`,`CANCELLED`→appropriate HTTP; **calculation version recorded.** 
- `POST /api/v1/risk/metrics` legacy shim; `POST /api/v1/portfolios/{id}/risk`; `GET /api/v1/risk-calculations`. 
- **Gate:** existing outputs match within agreed tolerances; no formula changes; errors consistent. 
### Phase 6 — Async workloads
- **RabbitMQ** `RunMonteCarloSimulationCommand`, `RecalculatePortfolioRiskCommand`, `EvaluateRiskLimitsCommand`, `GenerateRecommendationCommand`; events `PortfolioChangedEvent`,`HoldingChangedEvent`,`RiskCalculationCompletedEvent`,`RiskLimitBreachedEvent`,`SimulationCompletedEvent`,`RecommendationGeneratedEvent`. 
- `SimulationJob`; `POST /simulation/run` shim; `POST /portfolios/{id}/simulations`; `GET /simulation`; `GET .../{jobId}`; `DELETE` cancel only if safe; `GET /api/v1/simulation/defaults`. **HTTP 202 + stable id** for long runs; **Idempotency**. 
- **Transactional outbox:** business update + outbox in one PostgreSQL transaction; `OutboxPublisher` in `PortfolioRisk.Worker`; `ProcessedAt`, `RetryCount`, `LastError`, `NextAttemptAt`, `MessageId`, `CorrelationId`, `TraceParent`, `MessageType`, `MessageVersion`, `Payload`, `CreatedAt`, `LockedAt`, `LockOwner`. **Claim safely** `FOR UPDATE SKIP LOCKED`; mark publish safely; retry backoff; DLQ; poison; duplicate delivery; at-least-once; consumer inbox/`IdempotencyRecord`. 
- **Worker:** independently deployable `BackgroundService`; durable queue; prefetch; graceful shutdown; cancellation; retry; **worker→gRPC→Python**; results persisted; `SimulationCompletedEvent`. 
- **Move long Monte Carlo jobs** off HTTP request; `num_simulations` large threshold; memory-safe chunking in Python later **without changing seeded outputs**. 
- **Gates:** duplicate message; retry; DLQ; poison; worker restart recovery; concurrent workers; idempotency; outbox atomicity; trace propagation; ordering not assumed. 
### Phase 7 — Risk limits and recommendations
- `RiskLimit` (`organization_id`,`portfolio_id`,`metric`,`operator`,`threshold`,`currency`,`confidence`,`horizon`,`severity`,`enabled`,`audit`, `version`, `CreatedAt`,`UpdatedAt`,`CreatedBy`,`UpdatedBy`,`LastEvaluatedAt`,`LastBreachedAt`,`Cooldown`,`Notification`); `RiskLimitBreachedEvent`. 
- `/api/v1/risk-limits` CRUD + evaluate; `/api/v1/stress-scenarios`; `/api/v1/recommendations`. 
- **Scheduled evaluation** `ScheduledRiskRecalculation`, `RiskLimitMonitoring`, **outbox notifications**; **idempotent retries**; **no duplicate alerts** (dedupe + cooldown). 
- `RecalculatePortfolioRiskCommand`. 
- **Recommendation pipeline:** validated portfolio → `CalculateRisk` → optional `OptimizePortfolio` iff approved → rules/optimizer facts → optional LLM narrative `IRecommendationNarrativeProvider`; strict JSON schema; `ModelProvider`,`ModelVersion`,`PromptTemplateVersion`,`InputSnapshotHash`,`Output`,`SafetyWarnings`,`Timestamp`,`RecommendationVersion`,`RequestId`,`CorrelationId`. **Educational/illustrative; no trades; no DB mutation by LLM; no PII/secrets external; feature flag `Recommendations`,`RecommendationAi`.** Disabled/mock provider; timeout; circuit breaker; rate limit; retry; redaction; fallback message; **no silent fabrication.** 
- **Gate:** deterministic recommendations work without external LLM; AI feature-flagged; safe fallback; schema tests; audit. 
### Phase 8 — Frontend cutover
- `apiClient` base URL; auth; DTOs; **preserve UX + contracts**; `PATCH`; `SimulationDefaults`; `PortfolioSummary`; `Holding`; error `ProblemDetails`; `Idempotency-Key`; async polling; `refreshPrices`,`exportCsv`,`RiskBreakdown`,`stress`,`method/confidence/horizon`; **honest `null` vs 0**; no random. 
- **Route-by-route feature flag**; shadow-compare; **contract + E2E + manual verification**; screenshot comparison if available. 
- **Remove legacy FastAPI HTTP risk endpoints only after** compatibility tests + regression + E2E + rollback + consumer check; **do not delete FastAPI Python analytics.** 
- **Gate:** full end-to-end test passes (frontend→ASP.NET→Python→DB→cache→queue→worker→result→audit; risk-limit; recommendation disabled); **rollback documented + tested.** 

---

## 8. Risks

| Risk | Mitigation |
|---|---|
| **Silent financial change** from refactor, `sanitize→0`, `abs()`, `log` vs `simple`, `monte_carlo` misroute, cache stale. | Golden tests; documented issue; versioned `CalculationVersion`; old/new; no fix in migration phases. |
| **Calculation reproducibility** lost. | Input snapshot; seed; versions; `num_simulations`; NumPy pinned; deterministic test; `calculation_hash`. |
| **Market data differences.** | Same adjusted-close snapshot; provider; `asOf`; missing data; `source=synthetic`; no synthetic in prod; no silent reweighting without flag. |
| **Tenant breach.** | Claims; query filters; resource checks; cross-tenant tests; `organization_id` everywhere; no client tenant; audit; RLS optional; no tenant-bypass except explicit admin. |
| **Auth tokens.** | Short JWT; hashed rotating refresh; reuse revocation; HttpOnly secure cookies + CSRF; logout; no localStorage; key rotation; no secrets. |
| **Data migration.** | Additive; backup; backfill review; `NOT NULL` staged; migration test on copy; known `a1b2...`/`a07...` issue; no renames; no two owners. |
| **Calculation + event duplicates.** | Idempotency keys; `RiskCalculation.RequestHash`; outbox `MessageId`; consumer inbox; `SimulationJob`; at-least-once. |
| **FastAPI + ASP.NET concurrent writes.** | Shadow read first; feature flags; single writer per table/endpoint; transaction; no cache conflict; don't run duplicate jobs. |
| **RabbitMQ failures.** | Durable; DLQ; bounded retry; backoff; poison; prefetch; restart; graceful shutdown; trace. |
| **Redis correctness.** | Complete key; versioned namespace; tenant; TTL; invalidation; serialization version; no cache as source of truth; no `KEYS`. |
| **Performance / DoS.** | `num_simulations`,`k`,`n`,`time_horizon`,`lookback`, request size, rate limits, `RESOURCE_EXHAUSTED`, memory; **current `M*T*k` explosion**; async + capacity; cancellation. |
| **Python errors.** | Validate; map gRPC codes; don't expose internals; deadline; cancellation policy; `FAILED_PRECONDITION`; no broad catch-ignore. |
| **Event-loop blocking.** | Python separate process + `run_in_threadpool` legacy; async .NET; no numerical blocking in HTTP. |
| **AI safety.** | Disabled; schema; no PII; no trade; no deterministic replacement; provenance; safety; fallback. |
| **Secrets.** | No committed `.env`; `.env.example`; secrets manager; git history rotation; `postgres` compose local only; no secret logs; no JWT to Python. |
| **Frontend drift.** | Contract tests; DTOs; field aliases; don't remove currently broken but consumed `refreshPrices`. |

## 9. Test gates (every phase; actual outputs in phase reports)

```powershell
# .NET
dotnet restore
dotnet build -warnaserror
dotnet test --no-build
dotnet format --verify-no-changes
dotnet list package --vulnerable --include-transitive
dotnet ef migrations script --idempotent   # review

# Python
cd backend && venv/Scripts/python -m pytest app/tests -q      # legacy baseline
cd python-risk-engine && python -m pytest                     # new gRPC + golden
python -m grpc_tools.protoc ...                                # protobuf check
pip-audit / safety check

# Frontend
cd frontend && npm ci
npm run type-check
npm run lint                  # fixed to eslint
npm test
npm run build
npm audit

# Regression
# golden fixtures unchanged unless versioned correction
# contract tests legacy vs target; cross-tenant; idempotency; async; risk
```
**Do not continue after a failing build/test without reporting + correcting.** Failing baseline documented; Phase-0 didn't claim clean. 

## 10. Acceptance criteria

1. All Phase-0 documents complete + accurate. 
2. **ASP.NET Core** owns listed responsibilities; **Python** only quantitative; **frontend** only ASP.NET; no direct Python. 
3. **Versioned `/api/v1`**; legacy FastAPI shims; **OpenAPI**; compatible shapes; `ProblemDetails`; correlation. 
4. **JWT + rotating hashed refresh;** `HttpOnly`; CSRF; RBAC; tenant; audit. 
5. **Portfolio/holdings** CRUD + validation + `Decimal` + concurrency + tenant; **portfolio/risk/history**. 
6. **Risk:** all existing outputs preserved within tolerance; `historical`,`parametric`,`monte_carlo` **correctly implemented + versioned, not silently mislabeled**; known correctness issues resolved only with documented versioned tests OR remain documented open; `RunStressTest`; `RiskLimit`. 
7. **gRPC `risk.v1`** required methods + metadata + errors + cancellation + version + snapshot + `EngineVersion`. 
8. **Redis** tenant/versioned + complete + invalidation + TTL + serialization + metrics + stampede. 
9. **RabbitMQ + outbox** durable + versioned + DLQ + retry + idempotent + `SimulationJob` + events + worker + cancellation doc. 
10. **AI recommendation** optional + governed + deterministic base + disabled/mock + schema + audit + safety + feature flag + no PII + no trades. 
11. **Observability** logs/traces/metrics/correlation/health + readiness; no sensitive. 
12. **Docker Compose** full local; `.env.example`; multi-stage non-root; health; volumes; **CI**; **docs**; **migration/rollback**; **API compatibility**; **financial correctness**; **README**; **secret management**; **backup/restore**; **Kubernetes readiness**. 
13. **Tests:** domain/application/infrastructure/API/contract/architecture; golden; integration; frontend; **actual commands + results reported**. 
14. **No existing functionality removed.** 

## 11. Phase report template (required at end of every phase)

1. **Files inspected** (repo evidence; don't assume; `git diff`.) 
2. **Findings** (actual vs inferred; correctness issues; baseline test output). 
3. **Design decisions.** 
4. **Files created/modified.** 
5. **Commands executed.** 
6. **Build output summary.** 
7. **Test output summary.** 
8. **Known risks / deferred issues.** 
9. **Next phase.** 

**Never claim** file created / code tested / endpoint works unless implemented + verified. **Phase 0 created only `docs/architecture/*`; no implementation code; no formula changes.** 
