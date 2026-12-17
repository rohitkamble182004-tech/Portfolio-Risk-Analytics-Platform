# Phase 4A — Portfolio and holdings migration decisions

## Scope

Phase 4A migrates **portfolio and holdings persistence + REST compatibility** from legacy FastAPI to ASP.NET Core while preserving frontend shapes, legacy PUT/PATCH semantics, tenant security, auditability, decimal money/quantity, optimistic concurrency, FastAPI rollback, and unchanged Python analytics. Phase 4A does **not** begin Phase 4B risk orchestration, Phase 4C Redis redesign, Phase 4D RabbitMQ/outbox/worker, Phase 4E risk history/limits/monitoring, or Phase 4F frontend cutover. No FastAPI route or Python formula was removed or changed. No frontend file was changed.

## Fresh inspection

Inspected actual repository before editing:

- Legacy `backend/app/api/v1/portfolio.py`, `PortfolioService`, `PortfolioRepository`, SQLAlchemy `Portfolio` / `Holding`, Pydantic `PortfolioIn`, `PortfolioPatch`, `PortfolioCreate`, `PortfolioCreateResponse`, `PortfolioOut`, `HoldingOut`, `PortfolioSummary`, `HoldingIn`, `HoldingPatch`.
- FastAPI `CaseConversionMiddleware`: camelCase external JSON ↔ snake_case internal schemas.
- Frontend `frontend/services/portfolioApi.ts`, `frontend/hooks/usePortfolio.ts`, `frontend/utils/dataAdapter.ts`, `frontend/types/portfolio.ts`.
- `PortfolioRiskDbContext`, current `Portfolio` / `Holding`, `DailyPrice`, `Security`, existing `ExistingSchemaBaseline`, `AddEnterpriseIdentity`, generated migration + snapshot conventions.
- `ITenantContext`, `ICurrentUser`, `IPermissionService`, `PermissionConstants`, `EfCorePermissionService`, `EfCoreSessionValidator`, `AuditLog`, `AuditEvent`, `EfCoreAuditStore.Sanitize`, `ProblemResults`, `ExceptionHandlingMiddleware`, `CorrelationIdMiddleware`, security service extensions.
- `Python gRPC` contract and `RiskEngineGrpcClient` to confirm Phase 4A does not alter risk calculation or JWT forwarding.
- Existing test structure in Domain / Application / Infrastructure / API / Contract / Architecture.

## Schema mapping

### `portfolios`

Existing columns retained:

| Column | Type / constraints |
|---|---|
| `id` | `uuid`, PK |
| `name` | `character varying(128)`, not null |
| `value` | `numeric(18,4)`, not null |
| `created_at` | `timestamp with time zone`, not null, `now()` default |
| `updated_at` | `timestamp with time zone`, not null, `now()` default |
| `description` | `text`, nullable |
| `currency` | `character varying(10)`, not null |
| `benchmark` | `character varying(100)`, nullable |

Added only `organization_id uuid NOT NULL`, FK `FK_portfolios_organizations_OrganizationId → organizations.Id`, `ON DELETE RESTRICT`, index `IX_portfolios_OrganizationId`. No original type/default/constraint/index is removed or altered. `xmin` is PostgreSQL’s existing system column for optimistic concurrency; no schema column named `xmin` is created.

### `holdings`

Existing columns retained:

| Column | Type / constraints |
|---|---|
| `id` | `uuid`, PK |
| `portfolio_id` | `uuid`, not null, `holdings_portfolio_id_fkey → portfolios.id`, `ON DELETE CASCADE`, `IX_holdings_portfolio_id` |
| `ticker` | `character varying(10)`, not null |
| `weight` | `numeric(10,6)`, not null, `0.0`, retained; API `weight` output is computed current market-value weight, matching FastAPI |
| `quantity` | `numeric(18,6)`, not null |
| `avg_cost` | `numeric(18,6)`, not null |
| `asset_class` | `character varying(50)`, not null, `equity` default |

Added only `organization_id uuid NOT NULL`, FK `FK_holdings_organizations_OrganizationId → organizations.Id`, `ON DELETE RESTRICT`, indexes `IX_holdings_OrganizationId`, `IX_holdings_OrganizationId_PortfolioId`. No original type/default/constraint/index is removed or altered. `xmin` concurrency uses PostgreSQL `xmin`, no schema add. `securities`, `daily_prices`, and all other tables are not migrated or altered. No secrets are migrated.

### .NET types

- `decimal`: `Portfolio.Value`, `Holding.Quantity`, `Holding.AvgCost`, `Holding.Weight`, output `value`, `marketValue`, `pnl`, `returnPct`, `avgCost`, `marketValue`, `gainLoss`, `gainLossPct`, `weight`, current price enrichment output. No persisted money/quantity `double`. No silent decimal→double conversion.
- `Guid`: IDs + `OrganizationId`; `Holding.PortfolioId`.
- `DateTimeOffset`, UTC: `CreatedAtUtc`, `UpdatedAtUtc`, all audit timestamps; API serializes created/updated timestamps as UTC.
- `uint RowVersion` mapped to PostgreSQL `xmin` on `Portfolio` + `Holding`.
- Strings retain existing `name`, `description`, `currency`, `benchmark`, `ticker`, `assetClass`; `ticker` trims + uppercases like legacy; no ticker type change.

## Tenant + authorization

- `OrganizationId` on `Portfolio` + `Holding` is `Guid`, required, server-populated from `ITenantContext.OrganizationId`, which `CurrentUser` obtains from verified JWT claims `organization_id` / `org_id`, never request payload.
- No `organizationId`, `userId`, `role`, `permissions`, `tenantId`, or `organization` request field. Unknown extra JSON members cannot select tenant/user. `organizationId` output convenience fields are not added to responses.
- Actor ID comes from verified `ICurrentUser.UserId` (`sub` / `NameIdentifier`); no client actor selection.
- All `PortfolioController` endpoints `[Authorize]`; per endpoint `PortfolioRead`, `PortfolioWrite`, `PortfolioDelete`. Refresh/export require `PortfolioRead`; holdings + create/replace/patch require `PortfolioWrite`; portfolio delete requires `PortfolioDelete`.
- `PermissionRequirementHandler` rechecks persisted membership + `role_permissions`, not trusting JWT role/permission claims alone.
- EF Core global query filters on `Portfolio`, `Holding`, and related Phase 3 tenant tables: `_tenantContext.IsSystemContext || OrganizationId == _tenantContext.OrganizationId`. Repository queries also explicitly filter `organizationId`. Find/holding checks verify `OrganizationId`; cross-tenant rows return not found / denied. `FindAsync`, `FindForUpdateAsync`, `ListAsync`, `Add`, `Remove`, `ReplaceHoldings`, etc. take no client tenant id.
- Session validation + organization membership + security-stamp + active organization checks in Phase 3 JWT `OnTokenValidated`.
- Any explicit system-context use would need `ITenantContext.BeginSystemContext(reason, actorUserId)`; Phase 4A adds no broad system bypass. Bootstrap organization creation in migration is DB bootstrap only.
- Forbidden responses are `application/problem+json`, status 403, `errorCode=permission_denied`, safe title/detail, `correlationId`, `traceId`, `instance`, correlation header; not 500. Authorization middleware result handler maps only `Forbidden`; `Challenged` + success are delegated.
- `ProblemResults` safe ProblemDetails + `CorrelationIdMiddleware`; no raw exception/stack/secret/token/connection output. Validation uses safe field-oriented messages. `EfCoreAuditStore.Sanitize` scrubs unsafe audit payload keys + truncates correlation/trace/IP/user-agent. `SensitiveDataRedactor` scrubs logs. No audit payloads include request bodies, passwords, tokens, JWTs, connection strings, secrets, or sensitive raw data.

## REST contracts

Base `/api/v1/portfolios`, camelCase, ASP.NET `JsonSerializerOptions.PropertyNamingPolicy=CamelCase`, `PropertyNameCaseInsensitive`, web defaults in `Program`. FastAPI remains operational.

### Preserved `PortfolioSummary`

`id`, `name`, `value`, `holdingCount`, `createdAt`, `description`, `currency`, `benchmark`. Summary `value` is persisted portfolio value, `holdingCount` loaded holdings count. No snake_case rename. FastAPI `updatedAt` is not part of legacy `PortfolioSummary`, so it is not added.

### Preserved `PortfolioOut`

`id`, `name`, `description`, `currency`, `benchmark`, `holdings`, `value`, `marketValue`, `pnl`, `returnPct`, `createdAt`, `updatedAt`.

- `value` = persisted portfolio value.
- `marketValue` = sum holding market values.
- `pnl` = `marketValue - costBasis` only when `marketValue > 0`, else `0`.
- `returnPct` = `pnl / costBasis * 100` when `costBasis > 0`, else `0`. This is percentage, not fraction.
- `costBasis` internally = sum `quantity * avgCost`. No numeric-unit change.
- `HoldingOut`: `id`, `ticker`, `quantity`, `avgCost`, `assetClass`, `currentPrice`, `marketValue`, `weight`, `gainLoss`, `gainLossPct`. No `avg_cost`, `asset_class`, `current_price`, `market_value`, `gain_loss`, `gain_loss_pct`.
- `currentPrice` = latest known `daily_prices.close` for ticker, if present; otherwise `null`. No synthetic price. `marketValue=quantity*currentPrice` if known, else `0`. `gainLoss=marketValue-quantity*avgCost` if known, else `0`. `gainLossPct=gainLoss/(quantity*avgCost)*100` if known and cost >0, else `0`. `weight=holdingMarketValue/totalMarketValue` if total >0, else `0`. Price-provider errors are treated as no currently available prices, matching legacy fallback, without changing persisted data. Phase 4A does not redesign market-data ingestion.
- `PortfolioCreateResponse`: `id`, `name`, `description`, `currency`, `benchmark`. Legacy POST create creates empty portfolio, `value=0`, no holdings; it accepts `name`, optional `description`, `currency`, `benchmark`, not client organization. Status 201.

### Endpoint mapping + status

| Endpoint | Contract |
|---|---|
| `GET /api/v1/portfolios` | `PortfolioSummary[]`, `PortfolioRead`. |
| `POST /api/v1/portfolios` | `PortfolioCreateRequest`, `PortfolioCreateResponse`, status 201, `PortfolioWrite`, `portfolio.created`. |
| `GET /api/v1/portfolios/{id}` | `PortfolioOut`, `PortfolioRead`. |
| `PUT /api/v1/portfolios/{id}` | Legacy `PortfolioReplaceRequest`: required `name`, `value`, `holdings`; `value >0`; holdings `1..50`; holding `ticker`, `quantity`, `avgCost`, optional `assetClass=equity`; replace `name`, `value`, all holdings; **leave description/currency/benchmark untouched**. Holding IDs are reissued. `portfolio.updated`, removed + added holding events. |
| `PATCH /api/v1/portfolios/{id}` | `PortfolioPatchCommand` metadata-only; fields `name`, `description`, `currency`, `benchmark`; fields omitted unchanged; explicitly provided `description`/`benchmark` null clears; explicitly provided `description` empty string stays empty; explicitly provided `benchmark` empty string stays empty; `name`, `currency` cannot be null/empty; no holdings/value; `portfolio.updated`. |
| `DELETE /api/v1/portfolios/{id}` | 204, hard-delete portfolio + holdings via FK cascade, `PortfolioDelete`, `portfolio.deleted`. |
| `POST /api/v1/portfolios/{id}/holdings` | `HoldingAddRequest`; `ticker`, `quantity`, `avgCost`, optional `assetClass`; output `PortfolioOut`; `holding.added`. |
| `PATCH /api/v1/portfolios/{id}/holdings/{holdingId}` | `HoldingPatchRequest`; only `quantity`, `avgCost`, `assetClass`; omitted fields unchanged; output `PortfolioOut`; `holding.updated`. Unknown holding → not found. |
| `DELETE /api/v1/portfolios/{id}/holdings/{holdingId}` | Output `PortfolioOut`, status 200; `holding.removed`. Unknown `holdingId` on existing portfolio returns current `PortfolioOut`, matching legacy service. Unknown portfolio → not found. |
| `POST /api/v1/portfolios/{id}/refresh` | Requires portfolio; `PortfolioRead`. **501 Not Implemented** `ProblemDetails`, `errorCode=not_implemented`, no synthetic market data; no market-data redesign. `portfolio.refreshed` audit `{"outcome":"not_implemented"}`. |
| `GET /api/v1/portfolios/{id}/export` | `text/csv`, attachment `portfolio-{id}.csv`, `PortfolioRead`. CSV portfolio metadata + holdings; safe RFC-style quoting; `portfolio.exported`. |

### Validation + errors

- `name` required + trim + max 128.
- `value`, holding `quantity`, `avgCost` `decimal`, finite (decimal), `>0`.
- `quantity`/`avgCost` patch `>0` if provided; `assetClass` optional, max 50, `equity` default; `ticker` required max 10 after trim + uppercase.
- `currency` required max 10 if provided; `benchmark` max 100 if provided; `description` no sensitive-data scan but no raw logging; nullable.
- `Holdings` replace `List`, `1..50`.
- Validation status 422 `ProblemDetails`, `errorCode`, `correlationId`, `traceId` where app produces it; ASP.NET model validation emits `ValidationProblemDetails` + correlation header. No silently changed legacy fields.
- Not found → 404 `ProblemDetails`; conflict → 409 `ProblemDetails`; forbidden → 403 `ProblemDetails`; refresh not implemented → 501 `ProblemDetails`. Concurrency `DbUpdateConcurrencyException`, `DbUpdateException` translated in Infrastructure; controller references no EF Core. Concurrency conflicts never silently overwrite.
- **Known legacy mismatch:** Frontend `usePortfolioMutations.updatePortfolio` calls **PUT**, but sends partial metadata (`name`, `description`, `benchmark`, `currency`) without required legacy `value` + `holdings`. Legacy FastAPI also documents this mismatch. Phase 4A preserves legacy PUT full replacement, makes PATCH available + tested; it does not alter frontend. Frontend PUT users need explicitly use PATCH or send full legacy PUT. Phase 4F handles cutover only after approval.

## PUT vs PATCH decision

Legacy PUT = **full replacement**, not partial. Legacy PATCH = **metadata-only**. We preserve both exactly as currently implemented; no frontend change. Contract tests test `PUT` required `name`,`value`,`holdings` + `PATCH` partial + `PUT` partial rejection + `PATCH` fields. We do not invent server-side merging for PUT.

## Optimistic concurrency

- PostgreSQL `xmin` mapped `IsRowVersion().HasColumnName("xmin")`, no migration schema column.
- `RowVersion` read with query, checked on `SaveChangesAsync`, concurrent `xmin` change causes `DbUpdateConcurrencyException`, translated `PortfolioConflictException`, API 409. First writer wins; second does not silently overwrite. Concurrent holdings + portfolio + metadata share portfolio concurrency; holding `xmin` also checked for modifications. Conflict test verifies first writer remains.
- `CreatedAtUtc`/`UpdatedAtUtc` UTC; `UpdatedAtUtc` updated for portfolio + holding changes; `CreatedAtUtc` unchanged.

## Audit

Actions `portfolio.created`, `portfolio.updated`, `portfolio.deleted`, `holding.added`, `holding.updated`, `holding.removed`, `portfolio.refreshed`, `portfolio.exported`. All writes use `AuditLog.Create`, `EfCoreAuditStore.Sanitize`, safe JSON `{}`, or safe `format/outcome`, organization + actor + entity + entity ID + action + `CorrelationId`, `TraceId`, `IpAddress`, `UserAgent`, `OccurredAtUtc`, safe metadata. Business + audit changes are in one `SaveChangesAsync`, which saves atomically in one database transaction where possible; full replacement removes + adds + audits together. No event relay / outbox in Phase 4A. `Refresh` audits `not_implemented`, not falsely `refreshed prices`. `Export` audits after CSV generated. No Password/refresh/JWT/connection string/secret raw payloads. Correlation + trace + IP + user agent truncated. No client-selected actor/tenant.

## CSV + refresh boundaries

CSV headers: `portfolioId`, `portfolioName`, `description`, `currency`, `benchmark`, `value`, `marketValue`, `pnl`, `returnPct`, `createdAt`, `updatedAt`, `holdingId`, `ticker`, `quantity`, `avgCost`, `assetClass`, `currentPrice`, `holdingMarketValue`, `weight`, `gainLoss`, `gainLossPct`. Portfolio metadata repeated per holding; empty portfolio emits one metadata row. `Content-Type=text/csv`; `Content-Disposition=attachment; filename="portfolio-{id}.csv"`. CSV values invariant-culture numeric; timestamps `O`; UTC. No secrets.

`POST refresh` chooses permitted explicit **501** rather than calling FastAPI market data or inventing prices. Current price reads already-persisted `daily_prices`, but refresh does not ingest/update market data. Existing FastAPI `POST refresh` can serve as rollback/compatibility source if needed. Known limitation: `DailyPrice` current-price enrichment uses latest persisted `close`, not provider refresh; fields are present but may have no current value. FastAPI remains authoritative for currently served market-data behavior until a separate approved phase.

## Transaction + repository

- Application `IPortfolioRepository`, `IPortfolioPriceProvider`, `PortfolioApplicationService`; `PortfolioApplicationService` commands/queries + validation + permission + audit + mapping; `EfCorePortfolioRepository`, `DailyPricePortfolioPriceProvider`; explicit DTOs.
- `ReplaceHoldings` removes only holdings for this portfolio, inserts replacements with `PortfolioId` + `OrganizationId`, saves with portfolio + audit. `AddHolding`, `RemoveHolding`, `ReplaceHoldings`, `Remove`, `Add`. No direct controller `DbContext`. API references no EF Core.
- Cancellation tokens propagate.
- No Redis cache invalidation in Phase 4A because no cache redesign; FastAPI existing Redis keys unchanged. No queues. No JWT to Python. No risk calls. No formula changes.

## Compatibility + test evidence

Tests added/updated for domain invariants, construction, tenant + ownership, PATCH presence/null, PUT preservation, `PortfolioOut`, `HoldingOut`, `PortfolioSummary`, `PortfolioCreateResponse`, `PortfolioReplace`, `PortfolioPatch`, `HoldingAdd`, `HoldingPatch`, JSON camelCase, `value`, `marketValue`, `pnl`, `returnPct`, `holdingCount`, `avgCost`, `assetClass`, `createdAt`, `updatedAt`, `currentPrice`, `gainLoss`, `gainLossPct`, `weight`, decimal no-double, no-current-price, PUT full, PATCH partial, list/create/read/replace/patch/delete, holdings, cross-tenant, permission, ownership, 403 vs 500, concurrency 409, validation `ProblemDetails`, correlation, audit all events, safe payload, refresh 501, CSV, CSV quoting, FastAPI shape, no client tenant/user/role/permission, no EF in API, no infra in Application/Domain, no hardcoded secrets, no JWT to Python.

Fresh actual outputs in `docs/architecture/phase4a-execution-report.md`. Original Phase 3 tests remain; no previously passing test was intentionally removed. The old Phase 3 `No portfolio...` test was updated because Phase 4A now exposes portfolios; risk/simulation/auth/user remain excluded. Phase 3 `AddEnterpriseIdentity`-only test was scoped to stop at its target migration; separate Phase 4A migration test covers latest. Original four schemas in that Phase 3 test were adjusted only for the approved additive `organization_id`, not original-column changes. No test was silenced.
