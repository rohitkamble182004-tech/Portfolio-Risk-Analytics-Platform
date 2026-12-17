# CTO Architecture Review (M0)

**Status:** prepared for review only. No M1+ feature work has started; this document does not constitute approval.
**Baseline:** branch `wip/baseline`, commit `6d058e9 green baseline` (after `6738596 WIP: full tree before audit`).
**Scope:** repository `C:\Users\hp\Desktop\Portfolio-Risk-Dashboard`, audit performed 2026-12-17.
**Evidence rule:** all statements below are derived from files in this repository or from commands recorded in this session. No external verification, compliance certification, or production telemetry is claimed.

---

## 1. Baseline restoration evidence (Phase -1)

Complete backup and baseline sequence was executed before audit work:

| Step | Command / action | Actual result |
|---|---|---|
| Backup | `robocopy C:\Users\hp\Desktop\Portfolio-Risk-Dashboard C:\Users\hp\Desktop\Portfolio-Risk-Dashboard.backup /E` (with `MSYS_NO_PATHCONV=1` in Git Bash) | 56,104 files copied, ~2.4 GB, robocopy exit code 1 (success with files copied) |
| WIP commit | `git checkout -b wip/baseline` from `062e25f`; `git add -A`; `git commit -m "WIP: full tree before audit"` | commit `6738596`, 393 files staged/committed (build outputs excluded via `.gitignore`: `**/bin/`, `**/obj/`, `**/TestResults/`, `*.tsbuildinfo`) |
| EF repair | Snapshot regenerated from last clean generated Designer, corrupt `20261215115223_AddInviteEntity*` pair removed, `dotnet ef migrations add AddInviteEntity`, `dotnet ef migrations has-pending-model-changes` | clean migration `20261217073907_AddInviteEntity`, no shadow `OrganizationId1`, no pending model changes |
| Auth repair | `EfCoreAuthenticationService` implemented in place (no stubs) | see gate output below |
| Build gate | `dotnet build tests/PortfolioRisk.Tests.sln -warnaserror --nologo` | `Build succeeded. 0 Warning(s) 0 Error(s)`; also verified `dotnet build src/PortfolioRisk.sln -warnaserror --nologo`: `0 Warning(s) 0 Error(s)` |
| Infrastructure tests | `dotnet test tests/PortfolioRisk.Infrastructure.Tests/PortfolioRisk.Infrastructure.Tests.csproj --nologo` | `Passed! - Failed: 0, Passed: 34, Skipped: 0, Total: 34` |
| Application tests | `dotnet test tests/PortfolioRisk.Application.Tests/PortfolioRisk.Application.Tests.csproj --nologo --no-restore` | `Passed! - Failed: 0, Passed: 60, Skipped: 0, Total: 60` |
| Stub check | `grep -rn "NotImplementedException" src/PortfolioRisk.Infrastructure/Identity/EfCoreAuthenticationService.cs` | no matches (exit 1); repository-wide matches are three `PortfolioNotImplementedException` declarations/usages for the deliberately unimplemented legacy market-data refresh, not auth stubs |
| Green commit | `git commit -m "green baseline"` on `wip/baseline` | commit `6d058e9` |

Docker Desktop was started and verified (`docker info` reports Docker Desktop 4.83.0 / engine 29.6.2, WSL2 kernel) so the Testcontainers PostgreSQL tests could run.

---

## 2. What the repository actually is today

The product has already been migrated from the original FastAPI-only prototype to a **strangler architecture**:

- **Next.js pages-router frontend** (`frontend/`, pages `/`, `/portfolio`, `/risk/var`, `/risk/stress`, `/simulation`, `/settings`, plus auth pages `/login`, `/register`, `/risk-history`, `/risk-limits`) calling `/api/v1` with an axios client.
- **ASP.NET Core API** (`src/PortfolioRisk.Api`) hosting versioned REST endpoints, JWT bearer authentication, policy-based permission authorization, ProblemDetails, CORS allow-list, security headers, rate limiting, OpenAPI, health checks and OpenTelemetry hooks.
- **ASP.NET Core application/domain/infrastructure** layers implementing portfolio CRUD, risk orchestration, risk history, risk limits/breaches, simulation jobs, tenant query filters, EF Core migrations, Redis cache, transactional outbox and RabbitMQ publisher/consumers.
- **Independent worker** (`src/PortfolioRisk.Worker`) for outbox publishing, Monte Carlo simulation, risk-limit evaluation and simulation-completion consumption.
- **Internal Python gRPC risk engine** (`python-risk-engine/`) wrapping the preserved legacy analytics in `backend/app/analytics` via a legacy adapter; no public HTTP surface in the deployed stack.
- **PostgreSQL** (EF Core migrations preserve the original Alembic tables), **Redis**, **RabbitMQ** with DLQs, wired in `docker-compose.phase2.yml`.
- **Legacy FastAPI tree** (`backend/app/`, `backend/app_fastapi_archive/`) still in git but not deployed after Phase 4K; `Phase4kFastAPIDecommissionTests.cs` guards that state.
- **Multi-tenancy and auth** are implemented: verified JWT claims (`sub`, `organization_id`, `session_id`, `security_stamp`, roles/permissions) drive `ICurrentUser`/`ITenantContext`, EF global query filters enforce tenant scope, permissions are DB-backed, refresh tokens are hashed with rotation/family revocation on reuse, logout and logout-all exist, and audit logs are tenant scoped.

See `CURRENT_SYSTEM_ARCHITECTURE.md`, `PROJECT_FEATURE_INVENTORY.md` and the per-layer audits for the evidence trail.

---

## 3. CTO assessment

### 3.1 Strengths (keep, do not rewrite)

1. **Financial calculations were preserved, not reimplemented.** Python analytics remain the numeric source of truth; the gRPC wrapper and legacy adapter keep golden parity. Do not rewrite VaR/CVaR/Monte Carlo in C#.
2. **Tenant isolation is structural.** `ICurrentTenant`/`ITenantContext` with `HasQueryFilter` on tenant-owned entities plus explicit `IgnoreQueryFilters` in audited system paths is the right baseline. Client-supplied tenant/user IDs are not accepted for scoping in the new API.
3. **Session security is implemented with the expected primitives.** SHA-256 hashed refresh tokens, family rotation, reuse detection/revocation, lockout, audit actions and CSRF token issuance exist and are covered by 34 passing infrastructure tests.
4. **Additive migration discipline.** Existing Alembic tables were preserved; EF migrations are additive with a reviewed baseline. The corrupted Invite migration was repaired by regeneration, not by hand-editing the snapshot.
5. **Strangler lifecycle is documented with honest evidence.** Phase 4G–4K reports distinguish observed results, accepted risks (FastAPI authorization parity Path B, 4 h max per incident), and unavailable-environment results; do not erase those records.

### 3.2 Architecture-level concerns (must be resolved in M1+)

1. **Two API worlds remain in the repository.** The legacy FastAPI code is not deployed, but it is tracked and its Dockerfile/test compose still exist. Keep the guard tests; schedule a final removal decision only after consumers are confirmed. **Do not delete in M0.**
2. **Asset-class coverage is schema-level only.** `holding.asset_class` is a free string defaulting to `equity`; no instrument master table, no FX, no multi-asset pricing/risk model separation. The product target requires multi-asset support; M1 must add it as additive schema + domain rules, without duplicating `Portfolio`/`Holding`.
3. **Market-data ingestion is still prototype-grade.** yfinance is configured in the legacy Python service; `alpha_vantage` is declared but unused; synthetic fallback defaults on outside production; Finnhub is not wired. A production market-data adapter with provenance, staleness, rate-limit handling and test fixtures is required before multi-asset risk claims.
4. **No AI/LLM integration exists.** There is no Gemini/Groq provider, prompt registry, schema validation, provenance, redaction or circuit breaker. AI assistance must be additive, feature-flagged and must never replace deterministic risk calculations (see `AI_READINESS_AUDIT.md`).
5. **Frontend contract drift persists in places.** Auth/session pages exist, but request/response shapes and hard-coded parameters need reconciliation with the ASP.NET API; stress page results are still client-side simulations, not backend calculations. Contract tests, not visual inspection, must gate cutover.
6. **CI/CD and deployment hardening are absent.** No `.github/workflows`, no seed/provisioning job, no migration job separate from API replicas, no documented production secret manager, no vulnerability gates. Compose is for local Phase-2 topology only.
7. **Known accepted risks expire.** Phase 4J accepted FastAPI weaker auth/no tenant isolation for at most 4 h per incident. M0 review must decide whether to retain an emergency FastAPI rollback path; if retained, re-approve with a named owner and expiry, or remove it.

### 3.3 Target architecture direction (M1–M11, not implemented now)

- Keep the strangler boundary: Next.js → ASP.NET Core API → Python gRPC engine; Python owns quantitative logic, .NET owns auth, tenancy, orchestration, persistence, audit and external-provider integrations.
- Add **asset-class aware** instrument/pricing and risk models through additive schema and new services; do not fork existing portfolio entities.
- Add a **Finnhub-first market-data adapter** with explicit `source`, `as_of`, `synthetic=false` in production, Redis caching, rate-limit budgeting, and golden tests that use recorded fixtures rather than live calls.
- Add **deterministic recommendation facts** first; add LLM narrative only behind `FeatureFlags__RecommendationAi` with Gemini `gemini-2.5-flash` primary, Groq `llama-3.3-70b-versatile` fallback, strict JSON schema, input redaction, provider/model/prompt version recorded, timeouts/circuit breaker, and an honest "AI unavailable" fallback. Never let LLM output mutate portfolios or replace VaR/CVaR/Monte Carlo.
- Add **CI gates** that paste actual build/test/proto/frontend output for every milestone, and keep `docs/architecture/` decision/execution reports current.
- Keep the non-negotiables: no hand-edited EF snapshots, no `NotImplementedException` in production paths, no client-trusted tenant/user IDs, no fabricated data/citations/compliance claims.

---

## 4. Review decisions requested

| ID | Decision requested | Default recommendation |
|---|---|---|
| R1 | Keep or finally remove tracked FastAPI legacy tree after 4K | Keep guarded; schedule explicit removal in M2 with consumer sign-off |
| R2 | Approve asset-class extension model (additive `Instrument`/asset-class metadata vs free text) | Additive instrument/asset-class metadata, no replacement of `Portfolio`/`Holding` |
| R3 | Approve Finnhub as market-data provider and no synthetic data in production | Yes; fail closed when provider data unavailable |
| R4 | Approve AI provider routing and privacy boundary | Yes, feature-flagged, deterministic facts mandatory, no PII/secrets sent to providers |
| R5 | Approve Phase 4J accepted-risk renewal or closure | Close accepted-risk window; require fresh written approval if rollback is retained |

STOP condition: no M1 implementation until these M0 documents are reviewed and the above decisions are recorded.
