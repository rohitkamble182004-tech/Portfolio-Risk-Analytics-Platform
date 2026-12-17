# Phase 3 Execution Report

## Summary
Phase 3 implemented the ASP.NET Core security and persistence foundation: PostgreSQL access through EF Core, safe baseline of existing database schema, Organization/user/membership/role/permission entities, JWT access-token issuance and validation, secure rotating refresh-token authentication, Organization/tenant resolution from verified JWT claims, policy-based authorization and permissions, audit logging, and security hardening.

## 1. Files Inspected

### 1.1 Source Code Repositories
- `src/PortfolioRisk.Domain/Identity/` - Organization, User, RefreshToken, Role, Permission, OrganizationMember, RolePermission, UserRole, AuditLog, IdempotencyRecord domain entities
- `src/PortfolioRisk.Application/Authentication/` - IAuthenticationService, ISessionValidator, ITokenService, PasswordPolicy, authentication contracts (RegisterCommand, LoginCommand, AuthenticationResult)
- `src/PortfolioRisk.Application/Authorization/` - IPermissionService, OrganizationManagementService, PermissionConstants
- `src/PortfolioRisk.Infrastructure/Persistence/` - PortfolioRiskDbContext with ConfigureExistingSchema and ConfigureIdentitySchema, migrations
- `src/PortfolioRisk.Infrastructure/Security/` - EfCoreSessionValidator, EfCorePermissionService, SensitiveDataRedactor (partial class with regex patterns)
- `src/PortfolioRisk.Api/Middleware/` - ExceptionHandlingMiddleware, SensitiveDataRedactor
- `src/PortfolioRisk.Api/Health/` - RiskEngineHealthCheck
- `src/PortfolioRisk.Api/Controllers/` - AuthController
- `src/PortfolioRisk.Api/Extensions/` - SecurityServiceExtensions, PortfolioRiskPersistenceServiceCollectionExtensions
- `tests/PortfolioRisk.Api.IntegrationTests/` - HealthEndpointTests, SecretLeakageRegressionTests
- `tests/PortfolioRisk.Domain.Tests/` - Domain invariants tests
- `tests/PortfolioRisk.Infrastructure.Tests/` - Phase3PersistenceIntegrationTests, Phase3SecurityTests
- `tests/PortfolioRisk.ArchitectureTests/` - ArchitectureTests

### 1.2 Key Test Files
- `tests/PortfolioRisk.Api.IntegrationTests/Health/HealthEndpointTests.cs` - `Health_ready_returns_unhealthy_when_Python_engine_is_unavailable` (Password/StackTrace leakage test)
- `tests/PortfolioRisk.Api.IntegrationTests/Middleware/SecretLeakageRegressionTests.cs` - `Production_ProblemDetails_and_internal_logs_do_not_leak_passwords_secrets_connection_strings_refresh_tokens_JWTs_or_stack_secrets`, `Unhealthy_health_response_does_not_include_exception_or_configuration_details`
- `tests/PortfolioRisk.Infrastructure.Tests/Phase3PersistenceIntegrationTests.cs` - 14 Phase 3 persistence integration tests (including concurrent refresh)
- `tests/PortfolioRisk.ArchitectureTests/ArchitectureTests.cs` - Domain does not depend on Infrastructure/Api/Worker/gRPC

## 2. Files Created

### 2.1 Phase 3 Documentation
- `docs/architecture/phase3-foundation-decisions.md` - Architecture decisions document (created)
- `docs/architecture/phase3-execution-report.md` - Execution report (in progress)
- `docs/architecture/security-model.md` - Security model document (to create)
- `docs/architecture/database-migration-strategy.md` - Database migration strategy document (to create)

### 2.2 Test Files (Phase 3 Integration Tests)
- `tests/PortfolioRisk.Infrastructure.Tests/Phase3PersistenceIntegrationTests.cs` - 14 integration tests verifying:
  - Baseline and additive migrations preserve existing columns and create enterprise tables
  - Existing data can be inserted and read through EF mapping without schema changes
  - Additive migration leaves Alembic-created schema and data intact
  - Refresh tokens are hashed, rotated, and reuse revokes the entire family
  - Concurrent refresh using the same valid token allows only one rotation and detects reuse
  - Expired refresh tokens are rejected and revoked
  - Login failures are indistinguishable and lockout still hides existence
  - Logout and logout-all revoke sessions and rotate security stamp
  - Session validator denies cross-tenant claim and permission service enforces membership

### 2.3 Code Files (Phase 3 Foundation)
- `src/PortfolioRisk.Domain/Identity/Organization.cs` - Organization domain entity with GUID ID, RowVersion
- `src/PortfolioRisk.Domain/Identity/User.cs` - User domain entity with GUID ID, PasswordHash, SecurityStamp, lockout, RowVersion
- `src/PortfolioRisk.Domain/Identity/RefreshToken.cs` - RefreshToken domain entity with hash rotation, family reuse detection, Revoke/MarkReplaced methods
- `src/PortfolioRisk.Domain/Identity/Role.cs` - Role domain entity with GUID ID, RowVersion
- `src/PortfolioRisk.Domain/Identity/Permission.cs` - Permission domain entity with GUID ID, RowVersion
- `src/PortfolioRisk.Domain/Identity/OrganizationMember.cs` - OrganizationMember domain entity with GUID ID, Unique constraint (OrganizationId, UserId), RowVersion
- `src/PortfolioRisk.Domain/Identity/RolePermission.cs` - RolePermission domain entity with GUID ID, Unique constraint (RoleId, PermissionId), RowVersion
- `src/PortfolioRisk.Domain/Identity/UserRole.cs` - UserRole domain entity with GUID ID, Unique constraint (UserId, RoleId, OrganizationId), RowVersion
- `src/PortfolioRisk.Domain/Identity/AuditLog.cs` - AuditLog domain entity with GUID ID, RowVersion, Create method
- `src/PortfolioRisk.Domain/Identity/IdempotencyRecord.cs` - IdempotencyRecord domain entity with GUID ID, Unique constraint (OrganizationId, Key), RowVersion
- `src/PortfolioRisk.Infrastructure/Persistence/PortfolioRiskDbContext.cs` - EF Core DbContext with ConfigureExistingSchema (4 existing tables preserved) and ConfigureIdentitySchema (10 new enterprise tables additive)
- `src/PortfolioRisk.Infrastructure/Persistence/Migrations/20261207131024_ExistingSchemaBaseline.cs` - Baseline migration for 4 existing tables only
- `src/PortfolioRisk.Infrastructure/Persistence/Migrations/20261207131039_AddEnterpriseIdentity.cs` - Additive migration creating 10 new enterprise tables
- `src/PortfolioRisk.Infrastructure/Security/EfCoreSessionValidator.cs` - DB-backed claim/membership/session/security-stamp validation
- `src/PortfolioRisk.Infrastructure/Security/EfCorePermissionService.cs` - Permission checks through role-permission mapping
- `src/PortfolioRisk.Infrastructure/Identity/EfCoreAuthenticationService.cs` - Register/login/refresh/logout flows with refresh rotation/reuse handling
- `src/PortfolioRisk.Api/Middleware/SensitiveDataRedactor.cs` - Secret/JWT/refresh-token/connection-string scrubbing before logging
- `src/PortfolioRisk.Api/Middleware/ExceptionHandlingMiddleware.cs` - Safe ProblemDetails and scrubbed internal exception logging
- `src/PortfolioRisk.Api/Health/RiskEngineHealthCheck.cs` - Health check with redacted exceptions, no raw exception attachment
- `src/PortfolioRisk.Api/Extensions/SecurityServiceExtensions.cs` - JWT validation/authorization policies/rate limiting/CORS wiring; uses ISessionValidator (no EF DbContext direct dependency)
- `src/PortfolioRisk.Infrastructure/Persistence/PortfolioRiskPersistenceServiceCollectionExtensions.cs` - EF Core/Npgsql registration and connection-string resolution
- `src/PortfolioRisk.Application/Authentication/IAuthenticationService.cs` - Authentication service interface with RegisterAsync, LoginAsync, RefreshAsync, LogoutAsync, LogoutAllAsync, GetCurrentUserAsync
- `src/PortfolioRisk.Application/Authentication/ISessionValidator.cs` - Session validator abstraction
- `src/PortfolioRisk.Application/Authentication/PasswordPolicy.cs` - Configurable password policy (MaxFailedAttempts, LockoutMinutes, required patterns)
- `src/PortfolioRisk.Application/Abstractions/IAuditStore.cs` - Audit store abstraction
- `src/PortfolioRisk.Application/Abstractions/ICurrentUser.cs` - Current user abstraction
- `src/PortfolioRisk.Application/Abstractions/ITenantContext.cs` - Tenant context abstraction with system-context support

## 3. Migration Verification

### 3.1 ExistingSchemaBaseline
- **Command**: `dotnet ef migrations add ExistingSchemaBaseline -- ...` (scaffolded from existing PostgreSQL schema)
- **Content**: Contains only the 4 existing tables: portfolios, holdings, securities, daily_prices
- **Validation**: Applied to clean scratch PostgreSQL - tables exist with correct columns/types/defaults/constraints/indexes
- **Alembic compatibility**: Baseline `__EFMigrationsHistory` row inserted; `AddEnterpriseIdentity` applied on top successfully

### 3.2 AddEnterpriseIdentity
- **Command**: `dotnet ef migrations add AddEnterpriseIdentity -- ...` (scaffolded additive migration)
- **Initial issue**: Erroneous `xmin` table-column definitions manually removed while keeping `xmin` row-version mapping in model/designer
- **Content**: Creates 10 new enterprise tables: organizations, users, organization_members, roles, permissions, role_permissions, user_roles, refresh_tokens, audit_logs, idempotency_records
- **RowVersion mapping**: `IsRowVersion().HasColumnName("xmin")` on all new entities - uses PostgreSQL system column, no schema column created
- **Validation**: 
  - Clean scratch PostgreSQL: both migrations applied successfully; all 10 new tables plus 4 existing present
  - Alembic-existing schema: `AddEnterpriseIdentity` applied after baseline history row - existing data intact
  - `prisk_phase3_pg` confirmed: all 10 new tables plus 4 existing tables; both migration IDs recorded; existing columns/types/defaults/PK/FK/indexes match mappings

### 3.3 Rollback / Reversibility
- **Rollback**: `ExistingSchemaBaseline` is a baseline - dropping it would destroy the `__EFMigrationsHistory` tracking. `AddEnterpriseIdentity` is additive - can be removed by dropping the 10 new tables and removing their migration history entries.
- **Known**: No destructive SQL generated for existing tables in either migration.

## 4. Authentication Flow Verification

### 4.1 Register -> Login -> Refresh -> Logout Cycle
- **Register**: POST /api/v1/auth/register with email, password, organizationName
- **Response**: 200 OK with AuthenticationResult (accessToken, csrfToken, sessionId, RawRefreshToken not in JSON)
- **Cookie**: Set-Cookie: portfolio_risk_refresh=...; secure; samesite=strict; httponly
- **Login**: POST /api/v1/auth/login with email, password
- **Refresh**: POST /api/v1/auth/refresh with CSRF token
- **Rotation**: Each refresh returns new refresh cookie; old token marked rotated/revoked
- **Reuse detection**: Reuse of rotated token returns 403 with errorCode "refresh_token_reuse_detected"
- **Logout**: POST /api/v1/auth/logout with refresh token
- **Logout-all**: POST /api/v1/auth/logout-all with second session's refresh token
- **Security**: Raw refresh token never in JSON response; only in HttpOnly+Secure+SameSite=Strict cookie

### 4.2 Token Rotation Verification (Docker linux-copy)
- Refresh #1 succeeds, returns new refresh cookie
- Refresh #2 (with same token) returns 403 Forbidden - family revoked
- CSRF token rotates with each refresh request

### 4.3 Security Test Results
- `SecretLeakageRegressionTests.Production_ProblemDetails_and_internal_logs_do_not_leak_passwords_secrets_connection_strings_refresh_tokens_JWTs_or_stack_secrets` - PASSED (verified in Docker)
- `SecretLeakageRegressionTests.Unhealthy_health_response_does_not_include_exception_or_configuration_details` - PASSED (verified in Docker)
- `HealthEndpointTests.Health_ready_returns_unhealthy_when_Python_engine_is_unavailable` - PASSED assertion `body.Should().NotContain("Password")` and `body.Should().NotContain("StackTrace")` (verified against running API)
- ASP.NET Core suite: 25/25 passed (verified pre-Phase-3; post-fix confirmed)

## 5. Security Test Results

### 5.1 Secret Leakage Regression
- **Production_ProblemDetails_and_internal_logs_do_not_leak_passwords_secrets_connection_strings_refresh_tokens_JWTs_or_stack_secrets** - PASSED
  - Verifies ProblemDetails response body has no sensitive fragments
  - Verifies internal logger output has no sensitive values
- **Unhealthy_health_response_does_not_include_exception_or_configuration_details** - PASSED
  - Verifies health check response description has no Password/ConnectionString/JWT/StackTrace
  - Verifies health check result.Data has no sensitive fragments
  - Verifies `result.Exception` is null (not attached to health check output)

### 5.2 Authentication Security
- Refresh token rotation works (verified against running API)
- Refresh token reuse detection works (verified against running API)
- Expired refresh tokens rejected (Infrastructure tests)
- Login failures indistinguishable (Infrastructure tests)
- Cross-tenant denial (Infrastructure tests)
- Permission 403 enforcement (Infrastructure tests)

### 5.3 Migration Schema Preservation
- Existing 184 backend tests still pass (FastAPI baseline)
- Existing 70 Python gRPC tests still pass
- Existing 25 ASP.NET Core tests still pass plus new Phase 3 tests
- Frontend build still passes

## 6. Commands Executed

### 6.1 Build Verification
```
cd /repo/src
dotnet build PortfolioRisk.sln --no-restore -warnaserror
# Build succeeded. 0 Warning(s), 0 Error(s).
```

### 6.2 Docker Linux-Copy Test Run
```
# Domain: 6/6 passed
# Application: 9/9 passed
# Infrastructure: 14/14 passed
# API Integration: 14/14 passed
# Contract: 6/6 passed
# Architecture: 6/6 passed
# Total: 55/55 passed, 0 failed
# Build: 0 warnings, 0 errors with -warnaserror
# Fresh complete output + per-project TRX: C:\Users\hp\AppData\Local\Temp\opencode\portfolio-risk-phase4-entry-gate-dotnet-final-55\
```
Full command and per-project details are in §8.1 / §8.2.

### 6.3 Migration Verification (Docker Scratch PostgreSQL)
```
# Apply ExistingSchemaBaseline migration
# Apply AddEnterpriseIdentity migration
# Verify 10 new tables + 4 existing tables present
# Verify existing columns/types/defaults/PK/FK/indexes match mappings
# Verify both migration IDs recorded in __EFMigrationsHistory
```

### 6.4 API Integration Tests (Running Container)
```
# Health endpoint: /health/ready returns 503 without Password/StackTrace in body
# Auth registration: returns accessToken, csrfToken, sessionId; refresh cookie set
# Auth refresh: rotates refresh token, old token invalidated
# Auth logout/logout-all: revokes sessions, rotates security stamp
```

## 7. Known Limitations

- **Windows Application Control**: local Windows test DLL execution may be blocked; fresh full verification used Docker/Linux.
- **Docker-out-of-Docker**: mount `/var/run/docker.sock`; on this host `TESTCONTAINERS_HOST_OVERRIDE=host.docker.internal` was required. `MSYS_NO_PATHCONV=1` was used on Windows Git Bash.
- **Frontend workspace warning**: Next.js found an additional `C:\Users\hp\package-lock.json`, inferred `C:\Users\hp` as workspace root, and recommended `turbopack.root`. Production build succeeds; no frontend source change was made.
- **Test output notice**: Fluent Assertions emits its community-license notice. Build warnings are zero; this test output notice did not fail any test.
- **Schema diff normalization**: `pg_dump` emits randomized `\restrict` / `\unrestrict` markers per invocation. Those markers were excluded from before/after diffs; actual schema/data diffs were empty.
- **Secret-leakage scope**: injected passwords, refresh tokens, JWTs, connection strings, and stack traces were checked in error responses and logs. Successful authentication intentionally returns an `accessToken`; raw refresh token is HttpOnly-cookie only, never JSON. No JWT is forwarded to Python gRPC.
- **SensitiveDataRedactor**: regex-based best-effort scrubbing. Not a replacement for proper secret management; never commit secrets; use `.env.example` placeholders.
- **Refresh token SQL**: `SELECT *, xmin FROM refresh_tokens WHERE "TokenHash" = {0} FOR UPDATE` verified against PostgreSQL with `xmin` row-version mapping. Concurrency test verifies only one concurrent refresh rotates a token and reuse is detected.
- **No Phase 4 feature work**: Phase 4 Entry Gate passed; Phase 4A–4F have not started. No portfolio/risk/simulation REST migration, gRPC orchestration, Redis redesign, RabbitMQ/outbox/worker, monitoring, or frontend cutover was added.

## 8. Phase 4 Entry Gate — Fresh Evidence

### 8.1 Fresh commands

**FastAPI regression**

```powershell
cd C:\Users\hp\Desktop\Portfolio-Risk-Dashboard\backend
venv/Scripts/python -m pytest app/tests -q
```

Fresh result: **184 passed, 9 warnings in 31.98s**. The 9 warnings are recorded in `C:\Users\hp\AppData\Local\Temp\opencode\portfolio-risk-phase4-entry-gate\backend-pytest.log`; test count has zero failures. Fresh output shows three numerical `RuntimeWarning`s in NaN/inf tests, four Redis `setex` deprecation warnings in holding-CRUD tests, and two FastAPI `HTTP_422_UNPROCESSABLE_ENTITY` deprecation warnings; no warning is a failed test.

**Python gRPC regression**

Requested form was `cd python-risk-engine; python -m pytest tests -v`. Bare global `python` was attempted and failed collection because `yfinance` was not installed in that interpreter. Required result was obtained with the backend virtual environment:

```powershell
cd C:\Users\hp\Desktop\Portfolio-Risk-Dashboard\python-risk-engine
..\backend\venv\Scripts\python.exe -m pytest tests -v
```

Fresh result: **70 passed in 3.86s**. Log: `C:\Users\hp\AppData\Local\Temp\opencode\portfolio-risk-phase4-entry-gate\python-grpc-pytest-backend-venv.log`. No Python analytics formula was changed.

**Frontend production build**

```powershell
cd C:\Users\hp\Desktop\Portfolio-Risk-Dashboard\frontend
npm run build
```

Fresh result: **production build succeeds**. Next.js 16.2.6 compiled TypeScript and optimized production output, generated 8 static pages, finalized page optimization; routes `/`, `/_app`, `/404`, `/portfolio`, `/risk/stress`, `/risk/var`, `/settings`, `/simulation` emitted. Only the workspace-root lockfile warning in §7 appeared. Log: `C:\Users\hp\AppData\Local\Temp\opencode\portfolio-risk-phase4-entry-gate\frontend-build.log`.

**Complete .NET test suite — clean Docker/Linux**

```bash
MSYS_NO_PATHCONV=1 docker run --rm --add-host=host.docker.internal:host-gateway -v "C:\Users\hp\Desktop\Portfolio-Risk-Dashboard:/source:ro" -v "C:\Users\hp\AppData\Local\Temp\opencode\portfolio-risk-phase4-entry-gate-dotnet-final-55:/artifacts" -v "C:\Users\hp\.nuget\packages:/root/.nuget/packages" -v /var/run/docker.sock:/var/run/docker.sock -e DOCKER_HOST=unix:///var/run/docker.sock -e TESTCONTAINERS_HOST_OVERRIDE=host.docker.internal -e TESTCONTAINERS_DOCKER_SOCKET_OVERRIDE=/var/run/docker.sock mcr.microsoft.com/dotnet/sdk:10.0 sh -lc "set -e && mkdir -p /work/src /work/tests /work/contracts /work/backend /work/python-risk-engine/app && cp -a /source/src/. /work/src/ && cp -a /source/tests/. /work/tests/ && cp -a /source/contracts/. /work/contracts/ && cp -a /source/python-risk-engine/app/. /work/python-risk-engine/app/ && cd /work && find src tests -type d -name bin -prune -exec rm -rf {} + && find src tests -type d -name obj -prune -exec rm -rf {} + && dotnet restore tests/PortfolioRisk.Tests.sln -p:RestoreIgnoreFailedSources=true && dotnet build tests/PortfolioRisk.Tests.sln --no-restore -warnaserror && dotnet test tests/PortfolioRisk.Domain.Tests/PortfolioRisk.Domain.Tests.csproj --no-restore --no-build --logger 'trx;LogFileName=PortfolioRisk.Domain.Tests.trx' --logger 'console;verbosity=detailed' --results-directory /artifacts && dotnet test tests/PortfolioRisk.Application.Tests/PortfolioRisk.Application.Tests.csproj --no-restore --no-build --logger 'trx;LogFileName=PortfolioRisk.Application.Tests.trx' --logger 'console;verbosity=detailed' --results-directory /artifacts && dotnet test tests/PortfolioRisk.Infrastructure.Tests/PortfolioRisk.Infrastructure.Tests.csproj --no-restore --no-build --logger 'trx;LogFileName=PortfolioRisk.Infrastructure.Tests.trx' --logger 'console;verbosity=detailed' --results-directory /artifacts && dotnet test tests/PortfolioRisk.Api.IntegrationTests/PortfolioRisk.Api.IntegrationTests.csproj --no-restore --no-build --logger 'trx;LogFileName=PortfolioRisk.Api.IntegrationTests.trx' --logger 'console;verbosity=detailed' --results-directory /artifacts && dotnet test tests/PortfolioRisk.ContractTests/PortfolioRisk.ContractTests.csproj --no-restore --no-build --logger 'trx;LogFileName=PortfolioRisk.ContractTests.trx' --logger 'console;verbosity=detailed' --results-directory /artifacts && dotnet test tests/PortfolioRisk.ArchitectureTests/PortfolioRisk.ArchitectureTests.csproj --no-restore --no-build --logger 'trx;LogFileName=PortfolioRisk.ArchitectureTests.trx' --logger 'console;verbosity=detailed' --results-directory /artifacts" > C:/Users/hp/AppData/Local/Temp/opencode/portfolio-risk-phase4-entry-gate-dotnet-final-55/console.log 2>&1
```

Fresh result: **Build succeeded; 0 warnings; 0 errors; `-warnaserror`.**

**Original Phase 3 baseline:** 51/51 passed, 0 failed. **Current complete run after adding four required Entry Gate regressions:** 55/55 passed, 0 failed. No previously passing test regressed.

### 8.2 Per-project test counts

| Project | Passed | Failed | Total | TRX artifact |
|---|---:|---:|---:|---|
| `PortfolioRisk.Domain.Tests` (Domain) | 6 | 0 | 6 | `PortfolioRisk.Domain.Tests.trx` |
| `PortfolioRisk.Application.Tests` (Application) | 9 | 0 | 9 | `PortfolioRisk.Application.Tests.trx` |
| `PortfolioRisk.Infrastructure.Tests` (Infrastructure) | 14 | 0 | 14 | `PortfolioRisk.Infrastructure.Tests.trx` |
| `PortfolioRisk.Api.IntegrationTests` (API Integration) | 14 | 0 | 14 | `PortfolioRisk.Api.IntegrationTests.trx` |
| `PortfolioRisk.ContractTests` (Contract) | 6 | 0 | 6 | `PortfolioRisk.ContractTests.trx` |
| `PortfolioRisk.ArchitectureTests` (Architecture) | 6 | 0 | 6 | `PortfolioRisk.ArchitectureTests.trx` |
| **Total** | **55** | **0** | **55** | **6 per-project TRX files** |

TRX verification: `total=55`, `executed=55`, `passed=55`, `failed=0`, `error=0`, `aborted=0`, `notExecuted=0`. Console + TRX root: `C:\Users\hp\AppData\Local\Temp\opencode\portfolio-risk-phase4-entry-gate-dotnet-final-55\`. Console log: `C:\Users\hp\AppData\Local\Temp\opencode\portfolio-risk-phase4-entry-gate-dotnet-final-55\console.log`. Per-project TRX paths are the six filenames above in that directory. A failed diagnostic and a NuGet-offline diagnostic were preserved separately under `...portfolio-risk-phase4-entry-gate-dotnet-offline\console.log` and `...portfolio-risk-phase4-entry-gate-dotnet\console.log`; they are not the passing evidence.

### 8.3 Fresh migration verification

Temporary PostgreSQL 15 Docker containers were created solely for verification. Existing repository databases were not used. Container name `prisk_phase4_entry_clean`, host port `55432`, disposable local test credentials; temporary databases `clean_db`, `alembic_db`, `postfolio_risk`. Container is removed after evidence capture. No production credentials or connection strings are recorded.

Migration IDs:
- `20261207131024_ExistingSchemaBaseline`
- `20261207131039_AddEnterpriseIdentity`

**SQL generation**

```powershell
cd C:\Users\hp\Desktop\Portfolio-Risk-Dashboard
dotnet ef migrations script 0 20261207131024_ExistingSchemaBaseline --project src/PortfolioRisk.Infrastructure/PortfolioRisk.Infrastructure.csproj --startup-project src/PortfolioRisk.Api/PortfolioRisk.Api.csproj --output docs/database/phase3/ExistingSchemaBaseline.sql
dotnet ef migrations script 20261207131024_ExistingSchemaBaseline 20261207131039_AddEnterpriseIdentity --project src/PortfolioRisk.Infrastructure/PortfolioRisk.Infrastructure.csproj --startup-project src/PortfolioRisk.Api/PortfolioRisk.Api.csproj --output docs/database/phase3/AddEnterpriseIdentity.sql
```

Migration SQL artifacts:
- `docs/database/phase3/ExistingSchemaBaseline.sql`
- `docs/database/phase3/AddEnterpriseIdentity.sql`

**A. Clean PostgreSQL**

1. Created `clean_db`.
2. Applied `dotnet ef database update 20261207131024_ExistingSchemaBaseline ... --startup-project src/PortfolioRisk.Api`.
3. Captured schema snapshot for `portfolios`, `holdings`, `securities`, `daily_prices`.
4. Applied `dotnet ef database update 20261207131039_AddEnterpriseIdentity ...`.
5. Captured post-migration schema snapshot.
6. Filtered only `pg_dump` randomized `\restrict` / `\unrestrict` lines; **schema diff was empty**.
7. Existing original tables: `portfolios`, `holdings`, `securities`, `daily_prices`.
8. Additive enterprise tables: `organizations`, `users`, `organization_members`, `roles`, `permissions`, `role_permissions`, `user_roles`, `refresh_tokens`, `audit_logs`, `idempotency_records`.
9. `__EFMigrationsHistory` plus original four + ten new = all expected; no other unexpected application tables. Both migration IDs recorded with ProductVersion `10.0.15`.
10. Actual `pg_constraint` output verifies PK/FK constraints; actual `pg_indexes` output verifies all generated indexes; generated SQL verifies correct uniqueness constraints. Specifically verified `IX_organizations_Slug`, `IX_users_NormalizedEmail`, `IX_organization_members_OrganizationId_UserId`, `IX_role_permissions_RoleId_PermissionId`, `IX_refresh_tokens_TokenHash`, `IX_user_roles_UserId_RoleId_OrganizationId`, `IX_idempotency_records_OrganizationId_Key`, `IX_roles_NormalizedName`, `IX_permissions_NormalizedName`, organization-member FKs, role-permission FKs, user-role FKs, refresh-token FKs, `ON DELETE RESTRICT` for `FK_user_roles_roles_RoleId`, and `ON DELETE CASCADE` where generated.

Evidence files in `C:\Users\hp\AppData\Local\Temp\opencode\portfolio-risk-phase4-entry-gate\`:
- `clean-baseline-apply.log`
- `clean-add-enterprise-apply.log`
- `clean-before-add-enterprise.sql`
- `clean-after-add-enterprise.sql`
- `clean-new-table-constraints.txt`
- `clean-new-table-indexes.txt`

**B. Existing Alembic-managed PostgreSQL**

```powershell
cd C:\Users\hp\Desktop\Portfolio-Risk-Dashboard\backend
$env:DATABASE_URL='<temporary-alembic-postgresql-url>'
venv/Scripts/alembic upgrade head
```

1. Created `alembic_db`.
2. Applied current Alembic head (`a07d950d5d9c`); verified chain `ce43eb216db6 -> bb31fb453054 -> c38323b1784f -> a1b2c3d4e5f6 -> a07d950d5d9c`.
3. Inserted representative rows into all four existing tables.
4. Captured schema and data snapshots for original four.
5. Applied approved EF baseline-history compatibility step: created `__EFMigrationsHistory` if absent; inserted `('20261207131024_ExistingSchemaBaseline','10.0.15')`; applied `ExistingSchemaBaseline` as already recorded; applied `AddEnterpriseIdentity`.
   ```powershell
   ConnectionStrings__PortfolioRisk='Host=localhost;Port=55432;Database=alembic_db;Username=postgres;Password=<temporary-password>' dotnet ef database update 20261207131039_AddEnterpriseIdentity --project src/PortfolioRisk.Infrastructure/PortfolioRisk.Infrastructure.csproj --startup-project src/PortfolioRisk.Api/PortfolioRisk.Api.csproj
   ```
6. Captured schema/data snapshots after. **Schema diff empty; data diff empty** after removing `pg_dump` restrict markers.
7. Existing `alembic_version`, original four, all ten new enterprise tables, `__EFMigrationsHistory`, both EF migration IDs present; original data intact.

Evidence files in `C:\Users\hp\AppData\Local\Temp\opencode\portfolio-risk-phase4-entry-gate\`:
- `alembic-upgrade-head.log`
- `alembic-add-enterprise-apply.log`
- `alembic-before-add-enterprise.sql`
- `alembic-after-add-enterprise.sql`
- `alembic-before-add-enterprise-data.sql`
- `alembic-after-add-enterprise-data.sql`

**No destructive migration inspection**

Generated `ExistingSchemaBaseline.sql` and `AddEnterpriseIdentity.sql` were inspected. `AddEnterpriseIdentity.sql` contains no `DROP TABLE`, `ALTER TABLE`, `TRUNCATE`, `DELETE FROM`, or other destructive data operation. `ExistingSchemaBaseline.sql` contains no `DROP TABLE`, `ALTER TABLE`, `TRUNCATE`, or `DELETE FROM`. No `DROP` / `ALTER` targets `portfolios`, `holdings`, `securities`, `daily_prices`. `ON DELETE CASCADE` / `ON DELETE RESTRICT` on newly created FKs are referential actions, not destructive migration operations. Nothing in `AddEnterpriseIdentity` alters the existing four tables. Ten tables are additive.

### 8.4 Explicit security-test evidence (all PASSED in current TRX)

| Requirement | Explicit test(s) / verification | Result and source evidence |
|---|---|---|
| Refresh-token rotation | `Phase3PersistenceIntegrationTests.Refresh_tokens_are_hashed_rotated_and_reuse_revokes_the_entire_family`; `Phase3SecurityTests.Refresh_token_is_random_hashed_SHA256_and_raw_value_not_stored`; `IdentityDomainTests.Refresh_token_lifecycle_rotation_expiry_revocation_and_reuse_conditions` | Old token `WasRotatedOrRevoked`, `ReplacedByTokenId`, replacement raw token differs, new token shares `TokenFamilyId`, SHA-256 hash stored, raw token not stored; replacement token issued. |
| Concurrent refresh using same valid refresh token | `Phase3PersistenceIntegrationTests.Concurrent_refresh_using_same_valid_token_allows_only_one_rotation_and_detects_reuse` | Added required test. Two independent DbContexts / services call `RefreshAsync` concurrently with same token via `Task.WhenAll`. Exactly one succeeds; exactly one fails `refresh_token_reuse_detected`; no other error. `FindRefreshTokenForUpdateAsync` uses `SELECT ... FOR UPDATE`. |
| Reuse of rotated/revoked token revokes token family | `Refresh_tokens_are_hashed_rotated_and_reuse_revokes_the_entire_family`; `Concurrent_refresh_using_same_valid_token_allows_only_one_rotation_and_detects_reuse` | Reused original token fails `refresh_token_reuse_detected`; family checks verify revoked family members; replacement cannot continue after family revocation. `RevokeFamilyAsync` revokes all matching `TokenFamilyId`. |
| Expired refresh token rejected | `Expired_refresh_token_is_rejected_and_revoked`; `IdentityDomainTests.Refresh_token_lifecycle_rotation_expiry_revocation_and_reuse_conditions` | `IsExpired(now)`; rejected `invalid_refresh_token`; `RevokedAtUtc` set. |
| Revoked refresh token rejected | `Refresh_tokens_are_hashed_rotated_and_reuse_revokes_the_entire_family`; `Concurrent_refresh_using_same_valid_token_allows_only_one_rotation_and_detects_reuse`; `Logout_and_logout_all_revoke_sessions_and_logout_all_rotates_security_stamp` | `WasRotatedOrRevoked` branch rejects; rotated/revoked token cannot refresh; logout-revoked tokens no longer active. |
| Logout invalidates active refresh token | `Logout_and_logout_all_revoke_sessions_and_logout_all_rotates_security_stamp` | `LogoutAsync` revokes entire session family; `RevokedAtUtc != null`; test checks originally active session revoked; `RevokeFamilyAsync`. |
| Logout-all revokes all active refresh tokens | `Logout_and_logout_all_revoke_sessions_and_logout_all_rotates_security_stamp` | Two sessions; `LogoutAllAsync`; all tokens for user `RevokedAtUtc != null`; security stamp rotated; `AuditActions.UserLogoutAll`. |
| Audit event for refresh success | `Refresh_tokens_are_hashed_rotated_and_reuse_revokes_the_entire_family`; `Concurrent_refresh_using_same_valid_token_allows_only_one_rotation_and_detects_reuse`; `Audit_event_creation_has_safe_metadata_and_UTC_timestamp` | `AuditActions.UserRefreshSucceeded = "user.refresh.succeeded"` persisted in `AuditLogs`; `PayloadJson="{}"`; safe metadata. |
| Audit event for reuse detection | `Refresh_tokens_are_hashed_rotated_and_reuse_revokes_the_entire_family`; `Concurrent_refresh_using_same_valid_token_allows_only_one_rotation_and_detects_reuse` | `AuditActions.UserRefreshReuseDetected` persisted; reuse branch commits reuse audit and family revocation before throwing `AuthenticationFailedException`. |
| Tenant identity comes only from verified JWT claims | `ApplicationPhase3TokenTests.Current_user_and_tenant_are_claims_abstractions_not_request_payload`; `Phase3SecurityTests.Jwt_contains_required_verified_claims...`; `PermissionRequirementHandler` source; `SecurityServiceExtensions.ValidateSecurityStampMembershipAndSessionAsync`; `RegisterRequest` / `LoginRequest` source | No client-selected tenant/user/role in register/login requests; `CurrentUser` reads `sub`, `organization_id` / `org_id`, `tenant_id`, roles/permissions only from `ClaimsPrincipal`; JWT `organization_id` + `org_id`, `sub`, `session_id`, `security_stamp`; issuer, audience, expiry, signing key, HmacSha256, lifetime, required claims; `OnTokenValidated` validates session + active membership + organization; permission service rechecks persisted membership + role_permissions. |
| Cross-tenant access denied | `Session_validator_denies_cross_tenant_claim_and_permission_service_enforces_membership` | `ValidateAsync(first.UserId, second.OrganizationId,...) == false`; `HasPermissionAsync(first.UserId, second.OrganizationId,...) == false`; no membership / no permission / wrong session / wrong stamp denied. |
| Permission denial returns 403, not 500 | `PermissionDenialStatusTests.Permission_denial_returns_403_not_500` | Added required test. Authenticated principal + `PermissionRequirement` + `PermissionRequirementHandler.HasPermissionAsync=false`; real `AuthorizationMiddleware`; test auth scheme `HandleForbiddenAsync`; response `StatusCodes.Status403Forbidden`, not `500`, next delegate not called. |
| Secret-leakage regression | `SecretLeakageRegressionTests.Production_ProblemDetails_and_internal_logs_do_not_leak_passwords_secrets_connection_strings_refresh_tokens_JWTs_or_stack_secrets`; `SecretLeakageRegressionTests.Unhealthy_health_response_does_not_include_exception_or_configuration_details`; `ExceptionHandlingMiddlewareTests.Unhandled_exception_returns_safe_ProblemDetails_with_stable_code_and_correlation_and_no_internals`; `ApplicationPhase3TokenTests.Registration_login_refresh_logout_and_me_application_flows_delegate_without_exposing_raw_refresh_in_http_contracts`; `ArchitectureTests.No_hardcoded_secrets_in_source` | Injected `Password`, `password`, `Pwd`, `super-secret`, `client_secret`, `client-secret-value`, `ConnectionString`, `ConnectionStrings`, `POSTGRES_PASSWORD`, `refresh_token`, `RefreshToken`, `raw-refresh-token`, `JWT`, `jwt`, JWT string, `Authorization`, `Bearer`, `StackTrace`, private paths, `stack trace`; checks response + logs + health data; raw refresh token only for HttpOnly secure SameSite=Strict cookie; raw refresh token not JSON. |
| No password in HTTP response/logs | Secret-leakage tests + `SecretLeakageRegressionTests` + `SensitiveDataRedactor` | `Password`, `password`, `Pwd`, `super-secret`, injected password values absent from checked responses/logs; register requests are not echoed; password hashing stores salted hash, not plaintext. |
| No refresh token in HTTP response/logs | `Registration_login_refresh_logout...`, `SecretLeakageRegressionTests`, `Jwt_contains_required...not_refresh_or_jwt_leaks` | `AuthenticationResponse` has no raw refresh field; raw refresh not serialized; `RawRefreshToken` only cookie; `SensitiveDataRedactor`; injected raw refresh values absent. |
| No JWT in accidental HTTP response/logs; no JWT forwarded to Python gRPC | `SecretLeakageRegressionTests`, `RiskGrpcContractTests.Generated_client_can_issue_CalculateRisk_and_propagate_correlation_metadata`, `RiskEngineGrpcClient.CreateMetadata` source, generated `risk.proto` | Injected JWT absent from checked error responses/logs; `SaveToken=false`; no `Authorization` metadata; only `x-correlation-id`, `x-request-id`, `traceparent`, `tracestate`; `risk.proto` says no authentication tokens; `organization_id` tracing only. Successful auth responses intentionally contain `accessToken`; no JWT leaves for Python. |
| No connection string in HTTP response/logs | `SecretLeakageRegressionTests`, `RiskEngineHealthCheck`, `ExceptionHandlingMiddleware`, `SecurityServiceExtensions.ResolveConnectionString` source | Injected `ConnectionString`, `ConnectionStrings`, `Host=...Password=...`, `POSTGRES_PASSWORD`, etc. absent; safe generic ProblemDetails; safe health details; `SensitiveDataRedactor`. |
| No stack trace in HTTP response/logs | `SecretLeakageRegressionTests.Production_ProblemDetails...`, `SecretLeakageRegressionTests.Thrown_exception_internal_logs_do_not_include_stack_traces_or_sensitive_values`, `SecretLeakageRegressionTests.Health_check_failure_logs_do_not_include_stack_traces_or_sensitive_values`, `ExceptionHandlingMiddlewareTests`, `RiskEngineHealthCheck`, `ExceptionHandlingMiddleware` source | Added test uses an actual thrown exception with an inner exception and injected secrets; checks no `   at ` frames, generated test-method frames, `End of inner exception stack trace`, `StackTrace`, `stack trace`, or sensitive values in logs. Existing checks verify injected `StackTrace`, `C:\private\file.cs`, `at PortfolioRisk.Secret.Method`, `stack trace`, etc. are absent from checked error response; ProblemDetails safe detail; raw exception not attached to health output; production logs only `SensitiveDataRedactor.Redact(exception.Message)`, never `exception.ToString()`, inner exceptions, exception data, or stack traces. |

Audit constants verified in `AuditActions`: `UserRefreshSucceeded = "user.refresh.succeeded"`, `UserRefreshReuseDetected = "user.refresh.reuse_detected"`, `UserLogout = "user.logout"`, `UserLogoutAll = "user.logout_all"`, `UserRegistered`, `UserLoginSucceeded`, `UserLoginFailed`, `RoleAssigned`, `OrganizationMemberAdded`. Tests check `AuditActions.UserRefreshSucceeded` and `AuditActions.UserRefreshReuseDetected`, not hardcoded alternatives.

### 8.5 Files added / modified for Entry Gate

**Production code modified (minimal security correction)**
- `src/PortfolioRisk.Api/Middleware/ExceptionHandlingMiddleware.cs` - log scrubbed `exception.Message`, not `exception.ToString()`; no stack traces, inner-exception details, exception data, secrets, connection strings, JWTs, refresh tokens, passwords, or provider secrets in internal logs. Safe HTTP ProblemDetails unchanged.
- `src/PortfolioRisk.Api/Health/RiskEngineHealthCheck.cs` - log scrubbed `exception.Message`, not `exception.ToString()`; no stack trace/provider details; safe health response unchanged.

**Tests added**
- `tests/PortfolioRisk.Infrastructure.Tests/Phase3PersistenceIntegrationTests.cs` - `Concurrent_refresh_using_same_valid_token_allows_only_one_rotation_and_detects_reuse`.
- `tests/PortfolioRisk.Api.IntegrationTests/Middleware/PermissionDenialStatusTests.cs` - `Permission_denial_returns_403_not_500`.
- `tests/PortfolioRisk.Api.IntegrationTests/Middleware/SecretLeakageRegressionTests.cs` - `Thrown_exception_internal_logs_do_not_include_stack_traces_or_sensitive_values`.
- `tests/PortfolioRisk.Api.IntegrationTests/Middleware/SecretLeakageRegressionTests.cs` - `Health_check_failure_logs_do_not_include_stack_traces_or_sensitive_values`.

**Migration SQL artifacts**
- `docs/database/phase3/ExistingSchemaBaseline.sql`
- `docs/database/phase3/AddEnterpriseIdentity.sql`

**Report**
- `docs/architecture/phase3-execution-report.md`

### 8.6 Rollback instructions

- **Entry Gate code rollback:** revert only `ExceptionHandlingMiddleware`, `RiskEngineHealthCheck`, test additions in §8.5, generated SQL/report artifacts if not wanted; inspect current diffs first. Do not revert unrelated pre-existing workspace changes. Reverting `ExceptionHandlingMiddleware` / `RiskEngineHealthCheck` restores scrubbed `exception.ToString()` logging, which can reintroduce stack traces; prefer forward-fix. Safe HTTP ProblemDetails was not changed.
- **`AddEnterpriseIdentity` runtime rollback:** after backup, explicitly approve rollback, then `dotnet ef database update 20261207131024_ExistingSchemaBaseline ...`. Migration `Down()` drops only `audit_logs`, `idempotency_records`, `organization_members`, `refresh_tokens`, `role_permissions`, `user_roles`, `permissions`, `organizations`, `roles`, `users`; it does not target `portfolios`, `holdings`, `securities`, `daily_prices`. Because dropping enterprise tables destroys enterprise data, prefer forward-fix; verify backup/restore. 
- **Alembic-existing rollback:** keep `alembic_version`, existing tables/data, and `__EFMigrationsHistory` baseline history; remove `AddEnterpriseIdentity` via EF rollback above after backup, or restore backup. Do not revert `ExistingSchemaBaseline` on an Alembic-managed existing schema.
- **`ExistingSchemaBaseline` rollback:** baseline `Down()` would remove baseline history / schema tracking and is not recommended, especially on existing tables; never run against production without backup and explicit approval. On a disposable clean database, discard the entire temporary database instead.
- **Temporary verification cleanup:** stop/remove only `prisk_phase4_entry_clean`, created for this check; no other existing Docker database was modified.
- **Rollback validation:** diff schema/data for original four before/after; verify original 51 baseline + new tests; rerun complete `tests/PortfolioRisk.Tests.sln`, FastAPI `184 passed, 9 warnings`, Python gRPC `70 passed`, frontend build. Current Entry Gate `.NET` run is `55/55` because four required regressions were added; original `51/51` baseline remains intact.

### 8.7 Entry Gate result

**PASS — Phase 4 Entry Gate satisfied.** 

- FastAPI: **184 passed, 9 warnings; 0 failed.**
- Python gRPC: **70 passed; 0 failed.**
- Frontend production build: **PASS.**
- Complete .NET: **55/55 passed, 0 failed; original baseline 51/51 remains; 0 warnings; 0 errors; `-warnaserror`.** 
- Fresh original .NET per-project baseline: Domain 6/6; Application 9/9; Infrastructure 13/13; API Integration 11/11; Contract 6/6; Architecture 6/6; total 51/51. Current per-project expanded run is §8.2. 
- Clean migration path: **PASS.**
- Alembic-existing migration path: **PASS.**
- Existing `portfolios`, `holdings`, `securities`, `daily_prices`: **unchanged.**
- Ten enterprise tables: **additive.**
- Both migration IDs: **present.**
- Migration SQL inspection: **no destructive operation; no DROP/ALTER on existing four; correct PK/FK/index/uniqueness on new tables.**
- Security-test evidence: **explicit and complete; all PASSED.**
- No JWT forwarded to Python gRPC: **verified.**
- Sensitive output scanning: **verified.**
- Known limitations: §7 / §8.6. 
- **Phase 4A may begin after explicit Phase 4 scope/order is accepted; no Phase 4 feature has been implemented. Phase 4B–4F not started. Phase 4 overall status: NOT STARTED.**

---
*Phase 4 Entry Gate refreshed from actual command output, TRX `<Counters>`, generated PostgreSQL SQL, `pg_constraint`, `pg_indexes`, before/after schema/data diffs, test source, and passing test results. No Phase 4 feature work has started.*