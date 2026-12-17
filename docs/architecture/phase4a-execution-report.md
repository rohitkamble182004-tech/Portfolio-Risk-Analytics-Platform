# Phase 4A Execution Report — Portfolio and holdings migration

## Result

**Phase 4A: COMPLETE**, limited exactly to portfolio + holdings persistence, additive tenant ownership/backfill, ASP.NET Core REST compatibility, permissions, optimistic concurrency, audit, refresh/export boundary, CSV export, migration + rollback, tests, and documentation. FastAPI remains operational. No original table/column was removed/altered; no securities/daily_prices backfill; no FastAPI route removed; no frontend change; no Python formula/contract change.

**Explicit confirmation: Phase 4B has not started.** Phase 4C, Phase 4D, Phase 4E, Phase 4F have not started. No risk calculation orchestration, gRPC risk routing, Redis redesign, RabbitMQ, transactional outbox, worker, queue consumer, market-data ingestion redesign, risk history, risk limits, monitoring, recommendations, stress testing, AI, Kafka, FastAPI removal, frontend cutover, or Phase 4B+ work. Existing Redis keys unchanged. Phase 4A refresh returns explicit permitted **501**, does not fetch synthetic/fake prices, and does not call Python risk.

## Fresh baseline + final verification

### Baseline before Phase 4A changes

```powershell
cd C:\Users\hp\Desktop\Portfolio-Risk-Dashboard\backend
venv/Scripts/python -m pytest app/tests -q
# 184 passed, 9 warnings

cd C:\Users\hp\Desktop\Portfolio-Risk-Dashboard\python-risk-engine
..\backend\venv\Scripts\python.exe -m pytest tests -v
# 70 passed

cd C:\Users\hp\Desktop\Portfolio-Risk-Dashboard\frontend
npm run build
# production build succeeds

cd C:\Users\hp\Desktop\Portfolio-Risk-Dashboard\tests
dotnet test PortfolioRisk.Tests.sln
# 55 passed / 0 failed
```

(On Windows Git Bash use `../backend/venv/Scripts/python.exe`, not `..\backend\venv\Scripts\python.exe`.)

### Final commands executed

```powershell
cd C:\Users\hp\Desktop\Portfolio-Risk-Dashboard
dotnet restore tests/PortfolioRisk.Tests.sln
dotnet build tests/PortfolioRisk.Tests.sln --no-restore -warnaserror
```

```powershell
dotnet test tests/PortfolioRisk.Domain.Tests/PortfolioRisk.Domain.Tests.csproj `
  --no-restore --no-build `
  --logger "trx;LogFileName=PortfolioRisk.Domain.Tests.trx" `
  --logger "console;verbosity=detailed" `
  --results-directory C:\Users\hp\AppData\Local\Temp\opencode\portfolio-risk-phase4a-final

dotnet test tests/PortfolioRisk.Application.Tests/PortfolioRisk.Application.Tests.csproj `
  --no-restore --no-build `
  --logger "trx;LogFileName=PortfolioRisk.Application.Tests.trx" `
  --logger "console;verbosity=detailed" `
  --results-directory C:\Users\hp\AppData\Local\Temp\opencode\portfolio-risk-phase4a-final

dotnet test tests/PortfolioRisk.Infrastructure.Tests/PortfolioRisk.Infrastructure.Tests.csproj `
  --no-restore --no-build `
  --logger "trx;LogFileName=PortfolioRisk.Infrastructure.Tests.trx" `
  --logger "console;verbosity=detailed" `
  --results-directory C:\Users\hp\AppData\Local\Temp\opencode\portfolio-risk-phase4a-final

dotnet test tests/PortfolioRisk.Api.IntegrationTests/PortfolioRisk.Api.IntegrationTests.csproj `
  --no-restore --no-build `
  --logger "trx;LogFileName=PortfolioRisk.Api.IntegrationTests.trx" `
  --logger "console;verbosity=detailed" `
  --results-directory C:\Users\hp\AppData\Local\Temp\opencode\portfolio-risk-phase4a-final

dotnet test tests/PortfolioRisk.ContractTests/PortfolioRisk.ContractTests.csproj `
  --no-restore --no-build `
  --logger "trx;LogFileName=PortfolioRisk.ContractTests.trx" `
  --logger "console;verbosity=detailed" `
  --results-directory C:\Users\hp\AppData\Local\Temp\opencode\portfolio-risk-phase4a-final

dotnet test tests/PortfolioRisk.ArchitectureTests/PortfolioRisk.ArchitectureTests.csproj `
  --no-restore --no-build `
  --logger "trx;LogFileName=PortfolioRisk.ArchitectureTests.trx" `
  --logger "console;verbosity=detailed" `
  --results-directory C:\Users\hp\AppData\Local\Temp\opencode\portfolio-risk-phase4a-final
```

Required one-project-at-a-time `cd tests; dotnet test PortfolioRisk.Tests.sln --logger trx...` equivalent was verified; per-project commands above preserve separate `phase4a` evidence and accurate per-project counts. The complete `dotnet test PortfolioRisk.Tests.sln --no-restore -warnaserror` also passed in-session. Requested `phase4a-final` artifacts are in the directory above; six per-project TRX files + full console output + per-project console output + `phase4a` verification. The output name `phase4a-final.trx`, when run against the solution, must not be used to infer per-project counts from a single overwritten shared TRX; six project outputs are authoritative here.

### FastAPI

```powershell
cd C:\Users\hp\Desktop\Portfolio-Risk-Dashboard\backend
venv/Scripts/python -m pytest app/tests -q
```

**Fresh output:** `184 passed, 9 warnings in 41.57s`. Zero failed. The 9 inherited warnings are three numerical `RuntimeWarning`s in NaN/inf cases, four Redis `setex` deprecations, two FastAPI HTTP 422 deprecation warnings. FastAPI routes/schemas/services/repositories/models/migrations/Redis keys were not removed or renamed. Artifact `C:\Users\hp\AppData\Local\Temp\opencode\portfolio-risk-phase4a-final\backend.log`.

### Python gRPC

```powershell
cd C:\Users\hp\Desktop\Portfolio-Risk-Dashboard\python-risk-engine
..\backend\venv\Scripts\python.exe -m pytest tests -v
```

(On Windows Git Bash `../backend/venv/Scripts/python.exe`.) **Fresh output:** `70 passed in 22.49s`. No Python formula or gRPC contract/behavior changed. Artifact `C:\Users\hp\AppData\Local\Temp\opencode\portfolio-risk-phase4a-final\python-grpc.log`. (On PowerShell `..\backend\venv\Scripts\python.exe`.)

### Frontend

```powershell
cd C:\Users\hp\Desktop\Portfolio-Risk-Dashboard\frontend
npm run build
```

**Fresh output:** TypeScript finished; optimized production compile succeeded; 8/8 static pages generated; page optimization finalized. Routes `/`, `/_app`, `/404`, `/portfolio`, `/risk/stress`, `/risk/var`, `/settings`, `/simulation`. No frontend file was created/modified. Next.js generated `frontend/next-env.d.ts` route-type import change; it was reverted. Known non-failure warning: Next.js inferred `C:\Users\hp\package-lock.json`, selected `C:\Users\hp` workspace root, detected `frontend/package-lock.json`, suggested `turbopack.root`. Artifact `C:\Users\hp\AppData\Local\Temp\opencode\portfolio-risk-phase4a-final\frontend.log`. No frontend cutover.

### .NET output + counts

```text
Build succeeded.
    0 Warning(s)
    0 Error(s)
-Warnaserror
```

Per-project fresh output:

| Project | Passed | Failed | Skipped | Total | TRX artifact |
|---|---:|---:|---:|---:|---|
| Domain `PortfolioRisk.Domain.Tests` | 9 | 0 | 0 | 9 | `PortfolioRisk.Domain.Tests.trx` |
| Application `PortfolioRisk.Application.Tests` | 17 | 0 | 0 | 17 | `PortfolioRisk.Application.Tests.trx` |
| Infrastructure `PortfolioRisk.Infrastructure.Tests` | 18 | 0 | 0 | 18 | `PortfolioRisk.Infrastructure.Tests.trx` |
| API Integration `PortfolioRisk.Api.IntegrationTests` | 20 | 0 | 0 | 20 | `PortfolioRisk.Api.IntegrationTests.trx` |
| Contract `PortfolioRisk.ContractTests` | 9 | 0 | 0 | 9 | `PortfolioRisk.ContractTests.trx` |
| Architecture `PortfolioRisk.ArchitectureTests` | 9 | 0 | 0 | 9 | `PortfolioRisk.ArchitectureTests.trx` |
| **Total** | **82** | **0** | **0** | **82** | **6 TRX files** |

TRX `<Counters>` totals verified independently: `total=82`, `executed=82`, `passed=82`, `failed=0`, `error=0`, `timeout=0`, `aborted=0`, `inconclusive=0`, `notExecuted=0`. `notExecuted` + failed + error etc all zero. Build `0 Warning(s); 0 Error(s); -warnaserror`. Original 55 + Phase 4A additions/updates; no previously passing test intentionally removed or silenced. FluentAssertions emits non-failure community-license output in test console, not a test failure.

Artifacts root `C:\Users\hp\AppData\Local\Temp\opencode\portfolio-risk-phase4a-final\`:

- `PortfolioRisk.Domain.Tests.trx`
- `PortfolioRisk.Application.Tests.trx`
- `PortfolioRisk.Infrastructure.Tests.trx`
- `PortfolioRisk.Api.IntegrationTests.trx`
- `PortfolioRisk.ContractTests.trx`
- `PortfolioRisk.ArchitectureTests.trx`
- `dotnet-console-full.log`
- `dotnet-console.log`
- `backend.log`
- `python-grpc.log`
- `frontend.log`
- `docker-compose-up.log`
- `docker-compose-ps.log`
- `docker-compose-logs.log`
- `docker-compose-down.log`

## Optional Docker Compose check

```powershell
POSTGRES_PASSWORD=local-only-phase4a PORTFOLIO_RISK_API_PORT=5281 `
  docker compose -f docker-compose.phase2.yml up --build -d
POSTGRES_PASSWORD=local-only-phase4a PORTFOLIO_RISK_API_PORT=5281 `
  docker compose -f docker-compose.phase2.yml ps
POSTGRES_PASSWORD=local-only-phase4a PORTFOLIO_RISK_API_PORT=5281 `
  docker compose -f docker-compose.phase2.yml logs --tail=100
POSTGRES_PASSWORD=local-only-phase4a PORTFOLIO_RISK_API_PORT=5281 `
  docker compose -f docker-compose.phase2.yml down -v
```

Fresh `ps`: `portfolio-risk-api`, `portfolio-risk-engine`, `postgres`, `redis` all `Up`, healthy; API `5281->8080`. `logs --tail=100` no `ERROR`, `FATAL`, `Exception`, `Password=`, or `StackTrace`. Built successfully; `up` exit 0. Compose check does not replace fresh PostgreSQL migration verification. Containers + volumes created for check were removed; temporary disposable verification PostgreSQL container `prisk_phase4a_migration` stopped/removed. No pre-existing container was modified. On PowerShell set `$env:POSTGRES_PASSWORD='local-only-phase4a'`, `$env:PORTFOLIO_RISK_API_PORT='5281'`.

## Files inspected

- `backend/app/api/v1/portfolio.py`
- `backend/app/schemas/portfolio.py`
- `backend/app/services/portfolio_service.py`
- `backend/app/db/repositories.py`
- `backend/app/models/portfolio.py`, `holding.py`, `market.py`
- `backend/app/db/database.py`
- `backend/alembic/versions/*`, `backend/alembic/env.py`
- `backend/app/middleware/case_conversion.py`
- `frontend/services/portfolioApi.ts`, `frontend/services/apiClient.ts`, `frontend/hooks/usePortfolio.ts`, `frontend/utils/dataAdapter.ts`, `frontend/types/portfolio.ts`
- `src/PortfolioRisk.Domain/Portfolio.cs`, `Holding.cs`, `Common/*`
- `src/PortfolioRisk.Domain/Identity/*`
- `src/PortfolioRisk.Application/Abstractions/*`, `Authorization/*`, `Portfolio/*`
- `src/PortfolioRisk.Api/Controllers/*`, `Extensions/*`, `Middleware/*`, `Program.cs`
- `src/PortfolioRisk.Infrastructure/Persistence/*`, `Portfolio/*`, `Security/*`, `Identity/*`
- `src/PortfolioRisk.RiskGrpc/*`, `contracts/proto/risk/v1/risk.proto`
- `tests/PortfolioRisk.Domain.Tests`, `PortfolioRisk.Application.Tests`, `PortfolioRisk.Infrastructure.Tests`, `PortfolioRisk.Api.IntegrationTests`, `PortfolioRisk.ContractTests`, `PortfolioRisk.ArchitectureTests`
- `docs/database/phase3`, `docs/database/phase4a`, `docs/architecture/phase3-execution-report.md`, Phase 4A docs

## Files created / modified

### Domain

- `src/PortfolioRisk.Domain/Portfolio.cs`
  - `OrganizationId`, `RowVersion`; UTC `DateTimeOffset`; `decimal Value`; create/update/patch/replace/touch; name/description/currency/benchmark validation.
- `src/PortfolioRisk.Domain/Holding.cs`
  - `OrganizationId`, `RowVersion`; `decimal Quantity`, `AvgCost`, `Weight`; `Create`, `Update`; ticker/asset validation; `Guid PortfolioId`.

### Application

- `src/PortfolioRisk.Application/Portfolio/PortfolioContracts.cs`
  - `PortfolioSummary`, `PortfolioOut`, `HoldingOut`, `PortfolioCreateResponse`, `PortfolioCreateCommand`, `PortfolioReplaceCommand`, `PortfolioHoldingInput`, `PortfolioPatchCommand`, `HoldingAddCommand`, `HoldingPatchCommand`, `PortfolioRequestContext`, `PortfolioCsvExport`, audit actions, exceptions.
- `src/PortfolioRisk.Application/Portfolio/IPortfolioRepository.cs`
  - `IPortfolioRepository`, `IPortfolioPriceProvider`.
- `src/PortfolioRisk.Application/Portfolio/PortfolioApplicationService.cs`
  - list/create/read/replace/patch/delete, holding add/patch/remove, refresh boundary, CSV, permission + tenant + ownership + validation + audit + concurrency translation + output calculations + legacy mapping.

### Infrastructure

- `src/PortfolioRisk.Infrastructure/Persistence/PortfolioRiskDbContext.cs`
  - exact `portfolios` / `holdings`, new `organization_id`, FKs, indexes, `xmin`, query filters, `OrganizationId`, `RowVersion`, no original column removal.
- `src/PortfolioRisk.Infrastructure/Persistence/Migrations/20261208092502_AddPortfolioTenantOwnership.cs`
- `src/PortfolioRisk.Infrastructure/Persistence/Migrations/20261208092502_AddPortfolioTenantOwnership.Designer.cs`
- `src/PortfolioRisk.Infrastructure/Persistence/Migrations/PortfolioRiskDbContextModelSnapshot.cs`
- `src/PortfolioRisk.Infrastructure/Portfolio/EfCorePortfolioRepository.cs`
  - `EfCorePortfolioRepository`, atomic `SaveChangesAsync`, audit, replace/add/remove, `DbUpdateConcurrencyException` + `DbUpdateException` → `PortfolioConflictException`; `DailyPricePortfolioPriceProvider`.
- `src/PortfolioRisk.Infrastructure/Persistence/PortfolioRiskPersistenceServiceCollectionExtensions.cs`
  - DI `IPortfolioRepository`, `IPortfolioPriceProvider`, `PortfolioApplicationService`.

### API

- `src/PortfolioRisk.Api/Controllers/PortfolioController.cs`
  - all 11 Phase 4A endpoints, `[Authorize(Policy=...)]`, verified identity, safe `ProblemResults`, `ProblemDetails`, conflict/not-found/forbidden/validation/501/409/403, correlation + trace + IP + user agent, CSV.
- `src/PortfolioRisk.Api/Extensions/ProblemDetailsAuthorizationMiddlewareResultHandler.cs`
  - 403 `application/problem+json` `ProblemDetails`, `permission_denied`, `correlationId`, `traceId`; delegate challenged/success.
- `src/PortfolioRisk.Api/Extensions/SecurityServiceExtensions.cs`
  - register `ProblemDetailsAuthorizationMiddlewareResultHandler`; no JWT forwarding; verified JWT remains `SaveToken=false`.
- No change to `PermissionRequirementHandler` production logic; temporary instrumentation removed.

### Tests

- `tests/PortfolioRisk.Domain.Tests/PortfolioPhase4aTests.cs`
- `tests/PortfolioRisk.Application.Tests/Risk/Phase4aPortfolioApplicationTests.cs`
- `tests/PortfolioRisk.Infrastructure.Tests/Phase4aPersistenceIntegrationTests.cs`
- `tests/PortfolioRisk.Api.IntegrationTests/Phase4aPortfolioIntegrationTests.cs`
- `tests/PortfolioRisk.Api.IntegrationTests/Middleware/PermissionDenialStatusTests.cs` (allow + denial + 403 not 500; no test-only production logic)
- `tests/PortfolioRisk.ContractTests/Phase4aPortfolioContractTests.cs`
- `tests/PortfolioRisk.ArchitectureTests/Phase4aPortfolioArchitectureTests.cs`
- Existing Phase3 compatibility tests updated only for Phase4A additive `organization_id`, `AddEnterpriseIdentity` scoped test, `organization_id` inserts, and Phase4A exposure; no test weakened.

### Documentation

- `docs/architecture/phase4a-portfolio-migration-decisions.md`
- `docs/architecture/phase4a-execution-report.md`
- `docs/database/phase4a/portfolio-tenant-backfill-strategy.md`
- `docs/database/phase4a/AddPortfolioTenantOwnership.sql`
- `docs/database/phase4a/AddPortfolioTenantOwnership-rollback.sql`

## Migration strategy + evidence

### Additive schema + backfill

Migration `20261208092502_AddPortfolioTenantOwnership`. Add `organization_id uuid NULL`, reuse/create `organizations` `bootstrap`, backfill portfolio rows to bootstrap, backfill holdings through `portfolio_id`, set only newly added `organization_id NOT NULL`, add FKs + indexes. `organization_id` FKs reference `organizations."Id"`, `ON DELETE RESTRICT`. `holdings_portfolio_id_fkey`, original `id`, `name`, `value`, `created_at`, `updated_at`, `description`, `currency`, `benchmark`, `portfolio_id`, `ticker`, `weight`, `quantity`, `avg_cost`, `asset_class`, types, defaults, constraints, indexes retained. `xmin` is existing PostgreSQL system column, not `ADD`. No `DROP`, `TRUNCATE`, `DELETE`, `DROP TABLE`, `DROP COLUMN`, `DROP CONSTRAINT`, original `ALTER COLUMN`, table/column renames, secrets. `securities`, `daily_prices` not touched. `Down` removes only added `organization_id`, FKs + indexes; no original rollback. Full generated `Up` + `Down` SQL inspected.

### Fresh clean PostgreSQL evidence

Created disposable PostgreSQL 15 `clean_db`. Applied `ExistingSchemaBaseline`, `AddEnterpriseIdentity`, `AddPortfolioTenantOwnership`. Verified original four + ten + `__EFMigrationsHistory`; `organization_id uuid NO`; FKs + indexes; `organization_id` backfill; migration IDs `20261207131024_ExistingSchemaBaseline`, `20261207131039_AddEnterpriseIdentity`, `20261208092502_AddPortfolioTenantOwnership`. Snapshot checks confirm original columns before/after unchanged + `organization_id` added. `Down` + reapply verified `organization_id` + FKs + indexes removed then restored; original columns/data unaffected. Container removed.

### Fresh Alembic-existing PostgreSQL evidence

Created disposable PostgreSQL 15 `alembic_db`. Applied Alembic `a07d950d5d9c`. Inserted `portfolios`, `holdings`, `securities`, `daily_prices` representative original data. Created `__EFMigrationsHistory`; inserted `ExistingSchemaBaseline`; applied `AddEnterpriseIdentity`; snapshot original schema + data; applied `AddPortfolioTenantOwnership`. Schema/data compare confirms original schema + original values intact + additive `organization_id`; `portfolios` existing `value numeric(18,4)`, `holdings.quantity numeric(18,6)`, `holdings.avg_cost numeric(18,6)`, `holdings.weight numeric(10,6)` etc. `portfolio.organization_id` + `holding.organization_id` both backfilled to bootstrap id `00000000-0000-0000-0000-000000000001`. `alembic_version` + `__EFMigrationsHistory`; all original + new. Container removed.

Automated tests `Phase4aPersistenceIntegrationTests.OrganizationId_is_required_backfilled_consistent_and_indexed_without_changing_existing_columns`, `EF_mapping_tenant_filters_ownership_and_repository_behavior_are_enforced`, `Optimistic_concurrency...`, `Holding_replace...`, Phase3 compatibility; infrastructure test `Additive_enterprise...` scoped to `AddEnterpriseIdentity`, separate Phase4A. Migration `pg_dump` randomized `\restrict` / `\unrestrict` markers not relevant here; checks target actual schema/data.

### Rollback

- **Schema rollback:** `dotnet ef database update 20261207131039_AddEnterpriseIdentity ...` or generated `docs/database/phase4a/AddPortfolioTenantOwnership-rollback.sql`. Stop tenant-aware app writes. Backup `pg_dump` schema + data + `__EFMigrationsHistory`. Verify original tables/data. `DropColumn organization_id`, FKs + indexes are destructive **only for newly added tenant data**, not original columns/tables. Losing `organization_id` requires restore/re-backfill; prefer forward-fix. `Down` doesn't delete inserted `bootstrap`. No `DROP TABLE`. FastAPI doesn't require `organization_id`. Alembic `alembic_version` not rewound. Remove `AddPortfolioTenantOwnership` history only via EF `database update` or matching restore, not `alembic downgrade`. Reapply tested on disposable. No rollback for Phase 4B because Phase 4B not started.
- **Code rollback:** revert Phase4A domain/application/infrastructure/API/migration + tests/docs; FastAPI untouched and can serve rollback if DB additive `organization_id` remains (harmless) or migration reversed after backup. No frontend rollback. Revert no unrelated workspace changes.
- **Migration SQL rollback artifact** retains generated `DropForeignKey`, `DropIndex`, `DropColumn` only for `organization_id`; no original `DROP`. 

## API compatibility + PUT/PATCH decision

FastAPI camelCase external contracts; ASP.NET `CamelCase` + case-insensitive; response shapes + required fields preserved; no snake_case rename; no date/unit/numeric-unit changes; `decimal`, no persisted double; no organization/user/client tenant. Legacy `PUT` full `name`,`value`,`holdings`, replaces holdings + `value` + `name`, leaves `description`,`currency`,`benchmark` untouched; optional `assetClass`; no `id` input for replacement holdings. Legacy `PATCH` metadata-only + `exclude_unset` equivalent; optional `name`,`description`,`currency`,`benchmark`; omitted fields unchanged; explicitly supplied nullable `description`/`benchmark` clear; `name`,`currency` null rejected. Legacy `HoldingPatch` only `quantity`,`avgCost`,`assetClass`. Unknown `holdingId` on delete returns current portfolio output; unknown holding patch denied; unknown portfolio denied. `POST` create + `PortfolioCreateResponse`. `DELETE portfolio` 204. `DELETE holding` + `POST` + `PATCH holding` output `PortfolioOut`. `PUT` + `PATCH` output `PortfolioOut`. `GET list` + `GET read`. 

**Frontend known mismatch** not silently fixed in Phase4A: Frontend `PUT` helper sends partial metadata (`name`,`description`,`currency`,`benchmark`) while legacy PUT requires `value` + `holdings`. Existing frontend should use PATCH for partial updates; full PUT must send required legacy fields. No frontend change; contract test captures. 

**Market fields** output `value`, `marketValue`, `pnl`, `returnPct`, `holdingCount`, `currentPrice`, `marketValue`, `weight`, `gainLoss`, `gainLossPct`. `value` + `marketValue` + `pnl` + `returnPct`; `avgCost` + `assetClass`; `createdAt` + `updatedAt`. Portfolio `value` is cost/persisted value output field, `marketValue` current; `pnl` legacy checks `marketValue > 0`, not `value`; `returnPct` percentage. No formula change; FastAPI match. `marketValue` + `pnl` + `returnPct` values depend on already persisted `daily_prices`, not synthetic. No current price yields `currentPrice=null`, `marketValue=0`, `pnl=0`, etc. **Refresh** `501` permitted explicit unsupported; `portfolio.refreshed` `not_implemented`. **Export CSV** includes portfolio metadata + holdings; `Content-Type`, `Content-Disposition`, safe quoting; `portfolio.exported`. No risk call.

## Security-test evidence

Fresh Phase4A tests + existing Phase3 tests all passed:

- Tenant `organization_id` only from `ITenantContext`, itself only verified JWT `organization_id` / `org_id`; `CurrentUser`; no request `organizationId` / `userId` / `role` / `permission` / `tenantId`.
- `ITenantContext.OrganizationId`, `ICurrentUser.UserId`; no client-selected organization/user; no client-supplied roles/permissions.
- `[Authorize]` + `PortfolioRead`, `PortfolioWrite`, `PortfolioDelete`; `PermissionRequirementHandler` rechecks membership + `role_permissions`.
- `Portfolio` + `Holding` `OrganizationId`, query filters + repository filters; cross-tenant list/read/update/delete/holding/CSV/refresh denied/not found; other organization can't read; permission denied **403**, not 500; forbidden `ProblemDetails`.
- `ProblemDetailsAuthorizationMiddlewareResultHandler`; `ProblemResults`; correlation id + trace + instance + errorCode; `CorrelationIdMiddleware`; safe details; no `StackTrace`, password, refresh token, JWT, connection string, secret, raw provider/exception output.
- `AuditLog`, `EfCoreAuditStore.Sanitize`, safe payload; all 8 required actions. `Audit` `OrganizationId`, `ActorUserId`, `EntityType`, `EntityId`, `Action`, `CorrelationId`, `TraceId`, `IpAddress`, `UserAgent`, `OccurredAtUtc`, safe metadata. Business + audit `SaveChangesAsync`. No JWT to Python; `RiskGrpcContractTests.Generated_client...` checks no `Authorization`; `RiskEngineGrpcClient.CreateMetadata`; generated `risk.proto`.
- Phase3 `SecretLeakageRegressionTests`, `ExceptionHandlingMiddlewareTests`, `No_hardcoded_secrets_in_source`, `PermissionDenialStatusTests`, Phase4A `ProblemDetails` tests + `ArchitectureTests`. `SensitiveDataRedactor` still best effort. 
- `CreatedAtUtc`, `UpdatedAtUtc`, `OccurredAtUtc` UTC. Persisted `decimal`. Optimistic `xmin`.

## Known limitations

1. **Refresh `501`:** market-data refresh not migrated; no synthetic provider; no market-data redesign. `POST refresh` returns explicit `ProblemDetails` 501; `portfolio.refreshed` `not_implemented`. `DailyPrice` latest-close enrichment only uses already-present rows; otherwise output no current price. FastAPI can serve rollback; Phase 4B+ not started.
2. **Market value provider:** `DailyPricePortfolioPriceProvider` uses latest persisted `close`, not provider fetch. No market data ingestion; output can show no current price. `daily_prices` existing type mappings not changed in Phase4A.
3. **FastAPI `PUT` + Frontend mismatch:** frontend PUT sends partial metadata; legacy PUT full replacement. Use PATCH or full PUT. No silently changed frontend/frontend PUT or legacy PUT. 
4. **Bootstrap tenant:** migration backfills existing portfolio/holding rows to `bootstrap`, not arbitrary organization. No membership created. Existing FastAPI unaffected. Existing .NET tenant access requires verified JWT organization matching + membership + permission. Reassign `organization_id` requires separate reviewed data migration. No silently choose user organization. 
5. **`holdings` + `portfolio` composite match:** app + tenant query + create/update checks ensure match; DB has `holding→portfolio`, `holding→organization`, `portfolio→organization`, not added composite `(portfolio_id,organization_id)` matching FK. No schema requirement for composite in Phase4A; no original FK removed. 
6. **Concurrency response:** 409 conflict, no automatic retry/merge. Clients need re-read + reapply. Both portfolio + holding `xmin`. No idempotency record integration.
7. **Audit:** `PayloadJson` intentionally minimal `{}`, `format`, `outcome`, not full request; `EfCoreAuditStore` scans forbidden payload keys. No outbox. No secret. 
8. **Validation details:** safe `ProblemDetails`, not echo client payload. `ValidationProblemDetails` + `ProblemResults`. FastAPI 422 shape not silently rewritten. Error semantics `Unknown holdingId delete` matches legacy, not assumed. 
9. **CSV:** uses latest persisted price if present; no refresh. Content disposition `attachment`. No secrets. 
10. **No Phase 4B+** as above. 

## Final repository checks

```text
dotnet build src/PortfolioRisk.sln --no-restore -warnaserror    PASS 0 warnings / 0 errors
dotnet test tests/PortfolioRisk.Tests.sln ...                  PASS 82 / 82
FastAPI                                                        PASS 184 + 9 warnings
Python gRPC                                                    PASS 70
Frontend npm run build                                         PASS
Migration clean                                                PASS
Migration Alembic-existing                                     PASS
Migration down + reapply                                       PASS
Docker Compose                                                 PASS healthy + logs scan
git diff --check                                               PASS (pre-existing .gitignore line-ending notice only)
```

No claim beyond actual output. **Phase 4B has not started.**
