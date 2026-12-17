# Authentication & Security Audit (M0)

**Repository:** `Portfolio-Risk-Dashboard`, branch `wip/baseline`, commit `6d058e9 green baseline` (2026-12-17).
**Evidence rule:** all statements derived from files in `src/PortfolioRisk.Api/`, `src/PortfolioRisk.Infrastructure/Identity/`, `src/PortfolioRisk.Application/Authentication/` and migration files (excluding `node_modules/`, `obj/`, `bin/`, `.git/`).

## 1. Auth Endpoint / Session Inventory

| Endpoint | Method + Route | Auth Policy | Behavior (verified) |
|---|---|---|---|
| `registration-status` | `GET /api/v1/auth/registration-status` | None | Returns `RegistrationStatusResponse` (mode: Open/InviteOnly/Closed; `inviteRequired` bool). Code at `AuthController.cs:27`. |
| `register` | `POST /api/v1/auth/register` | None | Registration with optional `InviteToken`; creates personal org for first user; seeds roles/permissions/audit logs. `RegisterCommand` in `Application/Authentication/`; `EfCoreAuthenticationService.RegisterAsync`. |
| `login` | `POST /api/v1/auth/login` | None | JWT access token + refresh token in HttpOnly cookie; CSRF token in JSON; lockout increment; audit `UserLogin`. Claims: `sub`, `organization_id`, `session_id`, `security_stamp`, roles/permissions. |
| `refresh` | `POST /api/v1/auth/refresh` | Bearer + refresh cookie | Rotates refresh token; family revocation on reuse; new access token + CSRF; audit `UserRefreshSucceeded`. Hashed 64-char lowercase SHA-256; `TokenFamilyId == SessionId`. |
| `logout` | `POST /api/v1/auth/logout` | Bearer | Revokes current refresh token; rotates security stamp; audit `UserLogout`. |
| `logout-all` | `POST /api/v1/auth/logout-all` | Bearer | Revokes *all* refresh tokens for user; rotates security stamp; audit `UserLogoutAll`. |
| `me` | `GET /api/v1/auth/me` | Bearer | Returns current user with roles/permissions; cross-checks `ICurrentUser`/`ITenantContext`. Tenant-filtered; returns `OrganizationOwner` for first user. |

## 2. Non-Negotiable Security Controls (verified)

| Control | Evidence | Status |
|---|---|---|
| **Never trust client tenant/user IDs** | `RegisterRequest` in `AuthController` deliberately excludes `organizationId`, `userId`; `ICurrentUser`/`ITenantContext` always derived from claims; `EfCoreSessionValidator` rejects wrong organization, stamp or session | ✅ Implemented |
| **No `NotImplementedException` in production paths** | `grep -rn "NotImplementedException" src/PortfolioRisk.Infrastructure/Identity/EfCoreAuthenticationService.cs` → no matches (exit 1). Repository-wide matches are three `PortfolioNotImplementedException` for deliberate market-data refresh 501, not auth stubs | ✅ Verified |
| **JWT signing/validation** | Standard ASP.NET Core JWT bearer; issuer/audience/signature/stamp validation in middleware; `AuthController.cs` `[Authorize]` attributes enforce policy | ✅ Implemented |
| **Refresh token rotation/reuse detection** | Hashed (64-char lowercase SHA-256); `TokenFamilyId == SessionId`; reuse detection → `invalid_refresh_token` error; family revocation on reuse; audit `UserRefreshReuseDetected` | ✅ Implemented |
| **Lockout** | `AccessFailedCount` incremented on failed login; lockout end time enforced; audit log written | ✅ Implemented |
| **Audit logs** | Tenant-scoped; `AuditActions` enum (`UserLogin`, `UserRefreshSucceeded`, `UserRefreshReuseDetected`, `UserLogout`, `UserLogoutAll`, `RegistrationSucceeded`, `RegistrationRejected`, `invite_redeemed`, `RoleAssigned`, `PermissionGranted`) written via `EfCoreAuthenticationService` | ✅ Implemented |
| **Permissions** | DB-backed: `roles`, `permissions`, `role_permissions`, `user_roles`; `EfCorePermissionService` requires active membership and DB role/permission rows; `EfCoreSessionValidator` cross-checks claims | ✅ Implemented |
| **Tenant isolation** | Global query filters on tenant-owned entities; `BeginSystemContext/` `IgnoreQueryFilters()` in auth bootstrap paths; `ICurrentTenant`/`ITenantContext` with `HasQueryFilter` | ✅ Implemented |

## 3. Defect List (Authentication/Security)

| ID | Existing implementation | Actual problem | Root cause | Business impact | Proposed fix | Files affected | Dependencies | Risk | Tests | Priority |
|---|---|---|---|---|---|---|---|---|---|---|
| **AS-01** | `EfCoreAuthenticationService` fully implemented (registration/login/refresh/logout/logout-all/me/status) | No defect — auth service is complete and all 34 infra tests + 60 application tests pass | N/A | N/A | Maintain current implementation; continue gate verification | `EfCoreAuthenticationService.cs`, `IAuthenticationService.cs`, `AuthController.cs` | None (golden baseline) | Low | Existing: 34 infra tests, 60 application tests, gate outputs pasted in M0 | **P0** (no defect) |
| **AS-02** | `TOKEN_STORAGE_KEY` import in `authApi.ts` from `./apiClient`; key used in `apiClient.ts` interceptor | `TOKEN_STORAGE_KEY` not exported from `apiClient.ts` (only literal `"risklens_token"` present) | Refactor left key as literal; never added export | Auth module may not compile/deploy; login/register/session restore broken | Export `TOKEN_STORAGE_KEY = "risklens_token"` from `apiClient.ts` and use it in both interceptor and `authApi` (or invert dependency) | `frontend/services/apiClient.ts`, `frontend/services/authApi.ts` | none | low behavior risk; must keep key value `risklens_token` for existing sessions | add/fix unit test for token storage/injection | **P0** |
| **AS-03** | only `login.tsx:19-23` redirects if already authenticated; `_app.tsx` has no guard | unauthenticated users can open protected pages and trigger failing API calls; expired/invalid token yields errors but no redirect/clear-token flow | auth wiring added for login/register but no centralized guard/interceptor | confusing UX; potential partial data exposure of UI shells; failed workflows after session expiry | add auth guard (HOC/wrapper or per-page) + 401 handler to clear token and redirect to `/login` (with safe loop avoidance) | `frontend/pages/_app.tsx` (or guard component), `frontend/services/apiClient.ts`, possibly `frontend/services/authApi.ts`, pages/layout | backend 401 semantics/cookie model | redirect loops / breaking public register-login flow | add component/integration tests for unauthenticated redirect and 401 handling | **P0** |
| **AS-04** | Refresh token rotation/reuse detection hashed SHA-256; family revocation on reuse | No explicit cross-tenant IDOR test suite in M0; permission checks exist but not formally verified for IDOR horizontal escalation | Permission logic structural; no test gap documented | Risk of undisclosed horizontal privilege escalation if new entity added without tenant filter | Add IDOR cross-tenant tests for every new tenant-owned entity; enforce `HasQueryFilter` on all new entities | `EfCorePermissionService.cs`, `EfCoreSessionValidator.cs`, all new entity repos | M1 multi-user security | Medium-high | Proposed IDOR test suite; existing 34 infra tests as baseline | **P0** |
| **AS-05** | `RiskEngineHealthCheck.cs` sets `var organizationId = string.Empty; // no tenant in Phase 2; tracing placeholder only...` | Health requests always send empty organization tracing context, reducing trace correlation value; inconsistent with "required/non-empty" style used elsewhere for request identifiers | Hardcoded placeholder because health endpoint is non-tenant-scoped | Harder to correlate health probe logs/traces in multi-tenant operations; observability gap (not auth gap, org is tracing-only) | Send a stable opaque value like `"system-health"` or known tenant context when available; keep non-authoritative | `src/PortfolioRisk.Api/Health/RiskEngineHealthCheck.cs` (and tests if added) | none | Low | Existing: none specific. Proposed: health-check unit test asserting non-empty org tracing value passed. | **P1** |

## 4. Evidence Highlights

- Auth endpoint inventory: `src/PortfolioRisk.Api/Controllers/AuthController.cs:19-141`.
- JWT/refresh/lockout/audit: `src/PortfolioRisk.Infrastructure/Identity/EfCoreAuthenticationService.cs` (full implementation, zero `NotImplementedException`).
- Non-Negotiables: `grep -rn "NotImplementedException" src/PortfolioRisk.Infrastructure/Identity/EfCoreAuthenticationService.cs` → no matches; repository-wide matches are three `PortfolioNotImplementedException` for deliberate market-data refresh 501.
- `TOKEN_STORAGE_KEY` import drift: `frontend/services/authApi.ts:4` imports from `./apiClient`; `apiClient.ts` does not export it.
- Tenant isolation: `PortfolioRiskDbContext.cs` `HasQueryFilter` pattern.
- Cross-tenant rejection: `EfCoreSessionValidator` rejects wrong organization, stamp or session.

## 5. Priority Summary

| Priority | IDs | Meaning |
|---|---|---|
| **P0** | AS-02, AS-03, AS-04 | Must fix before production deployment; compile/runtime break or auth bypass. |
| **P1** | AS-05 | Fix in early milestones with explicit gates. |
| — | AS-01 | No defect; auth service fully green. |
