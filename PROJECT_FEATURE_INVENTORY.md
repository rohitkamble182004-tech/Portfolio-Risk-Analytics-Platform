# Project Feature Inventory (M0)

**Repository:** `Portfolio-Risk-Dashboard`, branch `wip/baseline`, commit `6d058e9`.
**Method:** direct source/docs/test inspection plus 2026-12-17 baseline gates (0 build warnings/errors; Infrastructure 34/34; Application 60/60; no auth stub). "Absent" below means searched for in `src/`, `frontend/` (excluding `node_modules`), `python-risk-engine/`, `contracts/` and docs and not found — not an assumption.

---

## 1. Delivered features (verified in code)

| Domain | Feature | Evidence | Status |
|---|---|---|---|
| Auth | Registration (Open/InviteOnly/Closed), invite redemption, first-user workspace owner, lockout, password policy | `src/PortfolioRisk.Infrastructure/Identity/EfCoreAuthenticationService.cs`; `RegistrationOptions.cs`; `PasswordPolicy.cs`; `Phase3PersistenceIntegrationTests.cs` | Implemented |
| Auth | Login/logout/logout-all/me/registration-status; JWT access tokens; hashed rotating refresh tokens with family revocation on reuse; CSRF token | `AuthController.cs`, `JwtTokenService.cs`, `RefreshTokenService.cs`, `EfCoreAuthenticationService.cs` | Implemented; 34/34 infra tests |
| Auth | DB-backed permissions, 4 system roles, active-membership checks, cross-tenant session rejection | `PermissionConstants.cs`, `EfCorePermissionService.cs`, `EfCoreSessionValidator.cs` | Implemented |
| Portfolios | List/create/get/PUT replace/PATCH metadata/delete; holdings add/patch/remove; CSV export | `PortfolioController.cs`, `PortfolioApplicationService.cs`, `EfCorePortfolioRepository.cs` | Implemented |
| Portfolios | Tenant filter + `xmin` optimistic concurrency + audit on mutations | `PortfolioRiskDbContext.cs`, `EfCorePortfolioRepository.SaveChangesAsync`, `PortfolioAuditActions` | Implemented |
| Risk | `POST /api/v1/risk/metrics` historical/parametric/monte_carlo; `GET /risk/methods` | `RiskOrchestrationController.cs`, `RiskApplicationService.cs`, `RiskEngineGrpcCalculationClient.cs` | Implemented; monte_carlo on metrics uses legacy historical fallback recorded in docs |
| Risk | Python gRPC engine: CalculateRisk, RunMonteCarlo, CalculateVolatilityMetrics, CalculateCovariance, CalculateDrawdown, health | `contracts/proto/risk/v1/risk.proto`, `python-risk-engine/app/servicers/risk_engine_servicer.py`, `app/grpc_server.py` | Implemented |
| Risk | Input validation, finite-number rejection, safe error mapping, trace context | `grpc_input_validator.py`, `RiskRequestJson`, `RiskProblemMapping` | Implemented |
| Risk history | `GET portfolios/{id}/risk-history` list/detail; persistence from risk/simulation results | `RiskManagementController.cs`, `RiskHistoryService.cs`, `EfCoreRiskHistoryRepository.cs`, migration `20261209120248_*` | Implemented |
| Risk limits | CRUD, list/detail, breach list, worker evaluation, idempotent breach events | `RiskManagementController.cs`, `RiskLimitService.cs`, `RiskLimitEvaluationService.cs`, `RiskLimitEvaluationConsumer.cs` | Implemented |
| Simulation | Sync `POST /simulation/run` shim; async `POST portfolios/{id}/simulations` (202) + status/result; seeded/unseeded; result persistence | `RiskOrchestrationController.cs`, `SimulationJobController.cs`, `SimulationJobService.cs`, `MonteCarloSimulationConsumer.cs` | Implemented |
| Async infrastructure | Transactional outbox, RabbitMQ topology with commands/events and DLQs, bounded retry, completion-event consumer | `EfCoreOutboxStore.cs`, `RabbitMqMessageBus.cs`, `RetryPolicy.cs`, `SimulationCompletedEventConsumer.cs`, Phase 4H/4I reports | Implemented |
| Cache | Versioned tenant-scoped Redis cache keys for risk results and invalidation on portfolio changes | `CacheKeyBuilder.cs`, `RedisCacheService.cs`, `CacheInvalidation.cs`, `docs/architecture/cache-key-and-invalidation-policy.md` | Implemented |
| Observability | Correlation IDs, JSON logs, security headers, OTel hooks, health endpoints | `Program.cs`, `CorrelationIdMiddleware.cs`, `OpenTelemetryExtensions.cs`, `HealthCheckExtensions.cs` | Implemented |
| Frontend | Pages `/`, `/portfolio`, `/risk/var`, `/risk/stress`, `/simulation`, `/settings`, `/login`, `/register`, `/risk-history`, `/risk-limits`; service/hook layers; Jest tests | `frontend/pages`, `frontend/hooks`, `frontend/services`, `frontend/__tests__` | Implemented (some contract gaps; see FRONTEND_AUDIT.md) |
| Testing | .NET unit/integration/architecture/contract/API/Worker suites; Python gRPC/golden/validation tests; frontend Jest suite | `tests/*`, `python-risk-engine/tests/*`, `frontend/__tests__/*` | Present; baseline gates for this M0 are the two .NET suites listed above |

---

## 2. Partial / constrained features

| Feature | What exists | Constraint / gap | Evidence |
|---|---|---|---|
| Multi-user/multi-org | Organizations, users, memberships, invites, owner role, tenant filters | One workspace per self-service registration by design; invite flow to existing org exists; no org-switching UI or admin user-management UI found | `docs/architecture/multi-tenant-design.md`, `EfCoreOrganizationManagementService.cs`, frontend services |
| Multi-asset | `holding.asset_class` free string default `equity`; risk engine works on tickers/weights generically | No instrument master, no asset-class-specific models, no FX, no multi-currency valuation; see M1 plan | `Holding.cs`, `PortfolioRiskDbContext.cs`, `contracts/proto/risk/v1/risk.proto` |
| Market data | Legacy yfinance provider + Redis cache in `backend/app/services/market_data_service.py`; cached daily-price provider in .NET | `alpha_vantage` configured but unused; Finnhub not wired; synthetic fallback default true outside production; no production provider contract | `backend/app/config.py`, `market_data_service.py`, `DailyPriceRiskMarketDataProvider.cs` |
| Stress testing | `/risk/stress` page with five scenario IDs and per-holding percentage impacts | Client-side randomized mock; scenario `parameters` unused; no server `RunStressTest` RPC | `frontend/hooks/useStressPage.ts`, `contracts/proto/risk/v1/risk.proto` |
| Market data refresh | `POST /portfolios/{id}/refresh` endpoint exists | Returns 501 from `PortfolioApplicationService.RefreshAsync` by explicit Phase 4A decision — do not call this "implemented" | `PortfolioApplicationService.cs:286`, `PortfolioController.cs:242` |
| AI assistance | None found (no Gemini/Groq/LLM provider, prompt registry, schema validator, or AI endpoint) | Target M1+ capability only; must be additive and feature-flagged | repo-wide search (excluding `node_modules`, `obj`, `bin`, `.git`) |
| Compliance/audit certifications | Domain audit log exists and is written for auth/portfolio/risk events | No compliance certification, no external signature claims; Phase 4J accepted-risk is an internal record only | `AuditLog.cs`, `AuditActions.cs`, `phase4j-conditional-closure-report.md` |

---

## 3. Deliberately retained / not deployed

- `backend/app/` (FastAPI HTTP API) — tracked, not part of active compose after Phase 4K; guard test `tests/PortfolioRisk.ArchitectureTests/Phase4kFastAPIDecommissionTests.cs`.
- `backend/app_fastapi_archive/` — untracked copy, excluded from pytest via `backend/pyproject.toml`.
- `backend/Dockerfile` still contains a FastAPI stage; not referenced by `docker-compose.phase2.yml`.
- `frontend/.env.local` points at `http://localhost:5280/api/v1` (`NEXT_PUBLIC_API_URL`); `NEXT_PUBLIC_API_BASE_URL` commented out.

---

## 4. Baseline verification used for this inventory

```text
dotnet build tests/PortfolioRisk.Tests.sln -warnaserror --nologo
Build succeeded.
    0 Warning(s)
    0 Error(s)

dotnet test tests/PortfolioRisk.Infrastructure.Tests/PortfolioRisk.Infrastructure.Tests.csproj --nologo
Passed!  - Failed:     0, Passed:    34, Skipped:     0, Total:    34

dotnet test tests/PortfolioRisk.Application.Tests/PortfolioRisk.Application.Tests.csproj --nologo --no-restore
Passed!  - Failed:     0, Passed:    60, Skipped:     0, Total:    60

grep -rn "NotImplementedException" src/PortfolioRisk.Infrastructure/Identity/EfCoreAuthenticationService.cs
(no matches)
```

---

## 5. M1+ feature gaps (planning inputs only; not implemented)

1. Finnhub market-data adapter with provenance, staleness and rate-limit budget; per-asset-class price models.
2. Instrument master and asset-class-aware risk model selection (equity, fixed income, crypto, commodities, FX) as additive schema/services.
3. Deterministic recommendation engine + feature-flagged Gemini/Groq narrative with strict schema, redaction and provider provenance.
4. Frontend contract hardening: wire method/confidence/horizon from UI, replace randomized stress outputs with backend results, align DTOs.
5. CI/CD, migration job, secret management, production deployment runbook, and final decision on FastAPI removal.
