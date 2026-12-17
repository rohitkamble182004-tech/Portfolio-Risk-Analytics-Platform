# Backend Audit (M0)

**Repository:** `Portfolio-Risk-Dashboard`, branch `wip/baseline`, commit `6d058e9 green baseline` (2026-12-17).
**Evidence rule:** all statements derived from files in this repository or from commands recorded in this session. No external verification.

## 1. API Surface Inventory

| Controller | Method + Route | Auth | What it does (implemented / 501 / stub) | Request / Response notes |
|---|---|---|---|---|
| `AuthController.cs` | `GET /api/v1/auth/registration-status` | None | Returns `RegistrationStatusResponse` (mode: Open/InviteOnly/Closed; inviteRequired) | Code verified in `AuthController.cs:27` |
| `AuthController.cs` | `POST /api/v1/auth/register` | None | Registration with optional `InviteToken`; creates personal org for first user; seeds roles/permissions/audit logs | `RegisterCommand` in `Application/Authentication/` |
| `AuthController.cs` | `POST /api/v1/auth/login` | None | JWT access token + refresh token in HttpOnly cookie; CSRF token in JSON; lockout increment; audit log | Claims: `sub`, `organization_id`, `session_id`, `security_stamp`, roles/permissions |
| `AuthController.cs` | `POST /api/v1/auth/refresh` | Bearer + refresh cookie | Rotates refresh token; family revocation on reuse; new access token + CSRF; audit log | `RefreshTokenService` hashed 64-char SHA-256; `TokenFamilyId == SessionId` |
| `AuthController.cs` | `POST /api/v1/auth/logout` | Bearer | Revokes current refresh token; rotates security stamp; audit `UserLogout` | Requires valid principal from claims |
| `AuthController.cs` | `POST /api/v1/auth/logout-all` | Bearer | Revokes *all* refresh tokens for user; rotates security stamp; audit `UserLogoutAll` | |
| `AuthController.cs` | `GET /api/v1/auth/me` | Bearer | Returns current user with roles/permissions; cross-checks `ICurrentUser`/`ITenantContext` | Tenant-filtered; returns `OrganizationOwner` for first user |
| `PortfolioController.cs` | `GET /api/v1/portfolios` | Bearer + policy | Lists portfolios tenant-scoped; supports filtering by organization | `xmin` optimistic concurrency on mutations |
| `PortfolioController.cs` | `GET /api/v1/portfolios/{id}` | Bearer + policy | Returns portfolio with holdings summary | |
| `PortfolioController.cs` | `POST /api/v1/portfolios` | Bearer + policy | Creates new portfolio | |
| `PortfolioController.cs` | `PUT /api/v1/portfolios/{id}` | Bearer + policy | Full replace of portfolio metadata | |
| `PortfolioController.cs` | `PATCH /api/v1/portfolios/{id}` | Bearer + policy | Partial metadata update | |
| `PortfolioController.cs` | `DELETE /api/v1/portfolios/{id}` | Bearer + policy | Deletes portfolio (cascade to holdings) | |
| `PortfolioController.cs` | `POST /api/v1/portfolios/{id}/holdings` | Bearer + policy | Adds a holding to portfolio | |
| `PortfolioController.cs` | `PATCH /api/v1/portfolios/{id}/holdings/{holdingId}` | Bearer + policy | Updates holding quantity/avgCost/assetClass | |
| `PortfolioController.cs` | `DELETE /api/v1/portfolios/{id}/holdings/{holdingId}` | Bearer + policy | Removes a holding | |
| `PortfolioController.cs` | `POST /api/v1/portfolios/{id}/refresh` | Bearer | **Deliberate 501** — throws `PortfolioNotImplementedException`; route exists but performs no refresh (Phase 4A decision) | See TD-08 technical debt register |
| `PortfolioController.cs` | `GET /api/v1/portfolios/{id}/export` | Bearer + policy | Returns CSV export of portfolio + holdings | |
| `RiskOrchestrationController.cs` | `POST /api/v1/risk/metrics` | Bearer + policy | Triggers risk metric calculation (historical/parametric/monte_carlo) via gRPC engine | Returns `RiskMetricsResponse`; finite-number validation |
| `RiskOrchestrationController.cs` | `GET /api/v1/risk/methods` | Bearer + policy | Returns available risk calculation methods | |
| `RiskOrchestrationController.cs` | `POST /api/v1/simulation/run` | Bearer + policy | **Sync compatibility shim** — runs Monte Carlo synchronously; returns result or error | Used by frontend for quick feedback; seeds `RandomSeed=0` |
| `RiskOrchestrationController.cs` | `POST portfolios/{id}/simulations` | Bearer + policy | **Async** — publishes `RunMonteCarloSimulationCommand`; returns 202 `simulationId` + `statusUrl` | Worker consumes, calls gRPC `RunMonteCarlo`, persists `SimulationResult` |
| `RiskOrchestrationController.cs` | `GET /simulations/{id}` | Bearer + policy | Returns simulation status and result | |
| `RiskOrchestrationController.cs` | `GET /simulations/{id}/status` | Bearer + policy | Returns simulation status string (queued/processing/completed/failed) | |
| `RiskManagementController.cs` | `GET /api/v1/risk-history` | Bearer + policy | Lists risk history entries scoped to portfolio from claims | |
| `RiskManagementController.cs` | `GET /api/v1/risk-history/{id}` | Bearer + policy | Returns detailed risk history entry | |
| `RiskManagementController.cs` | `GET /api/v1/risk-limits` | Bearer + policy | Lists risk limits for a portfolio (from claims `portfolioId` route + organization scope) | |
| `RiskManagementController.cs` | `GET /api/v1/risk-limits/{id}` | Bearer + policy | Returns single risk limit detail | |
| `RiskManagementController.cs` | `POST /api/v1/risk-limits` | Bearer + policy | Creates a new risk limit | |
| `RiskManagementController.cs` | `PUT /api/v1/risk-limits/{id}` | Bearer + policy | Updates a risk limit | |
| `RiskManagementController.cs` | `DELETE /api/v1/risk-limits/{id}` | Bearer + policy | Deletes a risk limit | |
| `RiskManagementController.cs` | `GET /api/v1/risk-limit-breaches` | Bearer + policy | Lists breaches for a portfolio | |
| `SimulationJobController.cs` | `POST portfolios/{id}/simulations` | Bearer + policy | Alias for `RiskOrchestrationController.cs` async simulation entry point | |
| `SimulationJobController.cs` | `GET simulations/{id}` | Bearer + policy | Returns simulation job detail | |
| `SimulationJobController.cs` | `GET simulations/{id}/status` | Bearer + policy | Returns simulation job status | |

## 2. Application Services (Domain logic; no numeric formulas in C#)

| Service | Responsibility | Key files |
|---|---|---|
| `EfCorePortfolioRepository` | CRUD + tenant-filtered queries + audit on save + `xmin` concurrency | `Infrastructure/Persistence/` |
| `EfCoreHoldingRepository` | CRUD + tenant filter + holding update (quantity/avgCost/assetClass) | `Infrastructure/Persistence/` |
| `RiskApplicationService` | Risk metrics orchestration; delegates to gRPC client; input validation | `Application/Risk/` |
| `SimulationJobService` | Creates/queries simulation jobs; commands worker via outbox | `Application/Simulation/` |
| `RiskLimitService` | CRUD + evaluation (worker-driven) + breach detection | `Application/RiskLimits/` |
| `RiskLimitEvaluationService` | Evaluates limits against current portfolio state; idempotent breach events | `Application/RiskLimits/` |
| `RiskHistoryService` | Persists risk calculation history from simulation results | `Application/RiskHistory/` |
| `CachePolicies` | Tenant-scoped Redis cache invalidation on portfolio mutation | `Infrastructure/Caching/` |
| `EfCorePermissionService` | DB-backed permission checks: active membership, role/permission rows | `Infrastructure/Identity/` |
| `EfCoreSessionValidator` | Rejects wrong organization, stamp or session in auth paths | `Infrastructure/Identity/` |
| `InviteTokenService` | `HashToken` (64-char lowercase SHA-256); token family management; reuse detection | `Infrastructure/Identity/` |
| `EfCoreAuthenticationService` | Registration (Open/InviteOnly/Closed), invite redemption, login, refresh rotation, logout/logout-all, me, registration-status, audit logs, role/permission seeding | `Infrastructure/Identity/EfCoreAuthenticationService.cs` — fully implemented, zero `NotImplementedException` |
| `PasswordPolicy` | Password strength validation | `Infrastructure/Identity/` |

## 3. Persistence / EF Core

| Component | Key facts |
|---|---|
| `PortfolioRiskDbContext.cs` | Tenant query filters (`IsSystemContext || e.OrganizationId == _tenantContext.OrganizationId`) on: portfolios, holdings, refresh_tokens, audit_logs, user_roles, organization_members, invites, risk_calculations, risk_history, risk_limits, risk_limit_breaches, simulation_jobs, outbox_messages, role_permissions, roles, permissions, users, organizations, organization_members. `BeginSystemContext/` `IgnoreQueryFilters()` used in auth bootstrap paths. |
| Migrations (clean, additive) | `20261207131024_ExistingSchemaBaseline` (portfolios, securities, holdings, daily_prices)<br>`20261207131039_AddEnterpriseIdentity` (organizations, permissions, roles, users, etc.)<br>`20261209120248_AddPhase4eRiskHistoryLimitsMonitoring` (risk_history, risk_limit_breaches)<br>`20261217073907_AddInviteEntity` (invites table; fixed Invite/Organization relationship)<br>`PortfolioRiskDbContextModelSnapshot.cs` — regenerated from last clean generated Designer; `dotnet ef migrations has-pending-model-changes` → "No changes have been made to the model since the last migration." |
| Key columns / constraints | `portfolios.organization_id` + bootstrap org (slug `bootstrap`, role `owner`) from `20261208092502_AddPortfolioTenantOwnership`<br>`holdings.asset_class` free string default `equity`<br>`risk_calculations, risk_history, risk_limits, risk_limit_breaches, simulation_jobs, outbox_messages` — all tenant-filtered<br>`refresh_tokens` tenant-scoped; `audit_logs` tenant-scoped<br>`money`: `numeric(18,4)`/`numeric(18,6)`/`numeric(18,8)` preserved from Alembic |
| Shadow FK fix | Root cause: `entity.HasOne<Organization>()` in `PortfolioRiskDbContext` → fixed to `entity.HasOne(e => e.Organization).WithMany().HasForeignKey(e => e.OrganizationId).OnDelete(DeleteBehavior.Cascade).HasConstraintName("FK_invites_organizations_OrganizationId")` |
| No pending model changes | Verified: `dotnet ef migrations has-pending-model-changes` reports `"No changes have been made to the model since the last migration."` |

## 4. Defects (Backend)

| ID | Existing implementation | Actual problem | Root cause | Business impact | Proposed fix | Files affected | Dependencies | Risk | Tests | Priority |
|---|---|---|---|---|---|---|---|---|---|---|
| **BD-01** | `PortfolioController.cs:242` `POST /portfolios/{id}/refresh` exists; `PortfolioApplicationService.cs:286` throws `PortfolioNotImplementedException` | Route exists but performs no refresh; clients may treat it as functional | Phase 4A explicitly deferred market-data refresh while preserving route for compatibility | Confusing API surface; stale prices if consumer calls it expecting updates | Implement via M2 market-data adapter or hide behind feature flag with documented ProblemDetails; keep explicit mapped error, never `NotImplementedException` | `PortfolioController.cs`, `PortfolioApplicationService.cs`, API contract tests | TD-08, M2 provider | Medium | API contract test asserting 501 mapping; post-M2 refresh test | **P1** |
| **BD-02** | `EfCorePermissionService.cs` active-membership checks; `EfCoreSessionValidator` cross-checks claims | No explicit cross-tenant IDOR test suite in M0; permission checks exist but not formally verified for IDOR horizontal escalation | Permission logic structural; no test gap documented | Risk of undisclosed horizontal privilege escalation if new entity added without tenant filter | Add IDOR cross-tenant tests for every new tenant-owned entity; enforce `HasQueryFilter` on all new entities | `EfCorePermissionService.cs`, `EfCoreSessionValidator.cs`, all new entity repos | M1 multi-user security | Medium-high | Proposed IDOR test suite; existing 34 infra tests as baseline | **P0** |
| **BD-03** | `PortfolioRiskDbContextModelSnapshot.cs` regenerated cleanly; no pending model changes | Snapshot was previously corrupted by hand-edit (shadow `OrganizationId1`); future hand-edit could reintroduce drift | Previous hand-edit of Designer snapshot | Broken schema migrations, incorrect FK constraints, silent tenant-isolation failure | Add CI gate `dotnet ef migrations has-pending-model-changes`; architecture test forbidding manual snapshot edits; regeneration-only workflow | `PortfolioRiskDbContextModelSnapshot.cs`, migrations dir, `.github/workflows/*` (new) | CI pipeline | High if drift reappears | `dotnet ef migrations has-pending-model-changes`; migration apply test on scratch PG | **P1** |
| **BD-04** | No `.github/workflows`; migrations applied by API startup (`Database.MigrateAsync` in composition root) | No enforced build/test/proto/frontend gates; no separate migration job; no documented production secret store or vulnerability scanning | Project in local/phase-evolution mode | Regressions can merge unnoticed; multi-replica startup migration races; secret handling undefined for production | Add CI pipelines that paste actual build/test/lint/proto/migration output; separate migration job; integrate secret manager and `dotnet list package --vulnerable`, `npm audit`, `pip-audit` | `.github/workflows/*` (new), Dockerfiles, `docs/architecture/operations-runbook.md` (new) | M9 | Medium-high | Pipeline logs; migration concurrency test; secret-scan check | **P1** |

## 5. Security Infrastructure

| Component | Behavior | Evidence |
|---|---|---|
| JWT signing/validation | Standard ASP.NET Core JWT bearer; issuer/audience/signature/stamp validation | `AuthController.cs` `[Authorize]` attributes; `JwtTokenService` |
| Refresh token rotation/reuse | Hashed (64-char lowercase SHA-256); `TokenFamilyId == SessionId`; reuse detection → `invalid_refresh_token` error; family revocation | `EfCoreAuthenticationService.cs`; `Phase3PersistenceIntegrationTests.cs` |
| Lockout | Entity `AccessFailedCount` incremented on failed login; lockout end time enforced | `EfCoreAuthenticationService.cs`; infra tests |
| Audit logs | Tenant-scoped; `AuditActions` enum (`UserLogin`, `UserRefreshSucceeded`, `UserRefreshReuseDetected`, `UserLogout`, `UserLogoutAll`, `RegistrationSucceeded`, `RegistrationRejected`, `invite_redeemed`, `RoleAssigned`, `PermissionGranted`) written via `EfCoreAuthenticationService` | `AuditLog.cs`, `AuditActions.cs` |
| Permissions | DB-backed: `roles`, `permissions`, `role_permissions`, `user_roles`; `EfCorePermissionService` requires active membership and DB role/permission rows | `PermissionConstants.cs`, `EfCorePermissionService.cs` |
| Tenant isolation | Global query filters on tenant-owned entities; `BeginSystemContext/` `IgnoreQueryFilters()` in auth bootstrap paths | `PortfolioRiskDbContext.cs` |
| Cross-tenant rejection | `EfCoreSessionValidator` rejects wrong organization, stamp or session; `EfCorePermissionService` requires active membership | `Infrastructure/Identity/` |

## 6. Build & Test Gates (Phase -1 verified)

```
dotnet build tests/PortfolioRisk.Tests.sln -warnaserror --nologo
Build succeeded.
    0 Warning(s)
    0 Error(s)

dotnet build src/PortfolioRisk.sln -warnaserror --nologo
Build succeeded.
    0 Warning(s)
    0 Error(s)

dotnet test tests/PortfolioRisk.Infrastructure.Tests/PortfolioRisk.Infrastructure.Tests.csproj --nologo
Passed! - Failed: 0, Passed: 34, Skipped: 0, Total: 34

dotnet test tests/PortfolioRisk.Application.Tests/PortfolioRisk.Application.Tests.csproj --nologo --no-restore
Passed! - Failed: 0, Passed: 60, Skipped: 0, Total: 60

grep -rn "NotImplementedException" src/PortfolioRisk.Infrastructure/Identity/EfCoreAuthenticationService.cs
(no matches; exit 1)

dotnet ef migrations has-pending-model-changes
No changes have been made to the model since the last migration.
```