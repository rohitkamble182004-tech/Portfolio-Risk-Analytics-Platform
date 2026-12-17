# Phase 4A — Portfolio tenant backfill strategy

## Goal + constraints

Additive tenant ownership for `portfolios` + `holdings` without changing original columns, types, defaults, constraints, indexes, `securities`, `daily_prices`, existing data, or FastAPI. No `DROP`, `TRUNCATE`, `DELETE`, type narrowing, table rename, column rename, or destructive data operation. Rollback only removes **newly added** `organization_id`, FKs + indexes after backup + explicit approval; it is not a guarantee that tenant backfill assignments can be reconstructed once removed.

## Migration

Name: `20261208092502_AddPortfolioTenantOwnership`  
Project: `src/PortfolioRisk.Infrastructure/PortfolioRisk.Infrastructure.csproj`  
Startup: `src/PortfolioRisk.Api/PortfolioRisk.Api.csproj`  
Prerequisite: `20261207131024_ExistingSchemaBaseline`, `20261207131039_AddEnterpriseIdentity`.  
Generated SQL: `docs/database/phase4a/AddPortfolioTenantOwnership.sql`.  
Rollback SQL: `docs/database/phase4a/AddPortfolioTenantOwnership-rollback.sql`.  
EF migration `Down`: drop new FKs + indexes + new `organization_id` only; no original table/column changes. No `xmin` schema creation.

## Ordered steps (single EF transaction when PostgreSQL DDL transactions are available)

1. `ALTER TABLE portfolios ADD organization_id uuid NULL;`
2. `ALTER TABLE holdings ADD organization_id uuid NULL;`
3. Reuse existing `organizations` row with `"Slug"='bootstrap'`; otherwise insert:
   - `"Id" = 00000000-0000-0000-0000-000000000001`
   - `"Name" = 'Bootstrap Organization'`
   - `"Slug" = 'bootstrap'`
   - `"IsActive"=TRUE`
   - `"CreatedAtUtc"=NOW()`, `"UpdatedAtUtc"=NOW()`
   The insertion is guarded `WHERE NOT EXISTS (SELECT 1 FROM organizations WHERE "Slug"='bootstrap')`. If a `bootstrap` organization already exists, its actual `"Id"` is reused; no organization row is overwritten.
4. Backfill `portfolios.organization_id` to the `bootstrap` organization `"Id"`, `WHERE organization_id IS NULL`. If another run partially filled rows, only remaining null rows are changed. No portfolio is assigned to an arbitrary tenant. `portfolios` not previously tenant-owned are assigned to `bootstrap`, as required; all currently non-null assignments are preserved.
5. Backfill `holdings.organization_id` from `portfolios.organization_id` `WHERE holdings.portfolio_id = portfolios.id AND holdings.organization_id IS NULL`. Holdings follow their portfolio; no independent guessing. No holding organization can be orphaned after portfolios backfill; existing `holdings_portfolio_id_fkey` protects relationship.
6. `ALTER TABLE portfolios ALTER COLUMN organization_id SET NOT NULL;`
7. `ALTER TABLE holdings ALTER COLUMN organization_id SET NOT NULL;`
8. `CREATE INDEX IX_portfolios_OrganizationId ON portfolios(organization_id);`
9. `CREATE INDEX IX_holdings_OrganizationId ON holdings(organization_id);`
10. `CREATE INDEX IX_holdings_OrganizationId_PortfolioId ON holdings(organization_id, portfolio_id);`
11. `ALTER TABLE holdings ADD CONSTRAINT FK_holdings_organizations_OrganizationId FOREIGN KEY(organization_id) REFERENCES organizations("Id") ON DELETE RESTRICT;`
12. `ALTER TABLE portfolios ADD CONSTRAINT FK_portfolios_organizations_OrganizationId FOREIGN KEY(organization_id) REFERENCES organizations("Id") ON DELETE RESTRICT;`

`SET NOT NULL` is applied **after** backfill. `organization_id` `ADD` + `SET NOT NULL` are additive for existing rows; original columns are not modified. FKs reference `organizations."Id"`, which exists + `organizations."Slug"` unique. `organizations` remains additive from `AddEnterpriseIdentity`. No `ON DELETE CASCADE` on newly added `OrganizationId`; `ON DELETE RESTRICT`. Existing `holdings_portfolio_id_fkey` `ON DELETE CASCADE` remains untouched. `portfolio_id` still points to `portfolios.id`. Application checks `holding.OrganizationId == portfolio.OrganizationId`; DB composite tenant FK is not required by Phase 4A. No `securities` / `daily_prices` backfill.

## Application + query-filter alignment

- New portfolio `organization_id = ITenantContext.OrganizationId` from verified JWT.
- New holding `organization_id = portfolio.OrganizationId`; query + app checks ensure portfolio belongs to same organization.
- Portfolio `OrganizationId`, Holding `OrganizationId` EF query filters + explicit repository `organizationId`.
- Existing FastAPI rows after migration use `bootstrap`; FastAPI itself need not read `organization_id`, so legacy FastAPI can continue operating. .NET tenants cannot see `bootstrap` rows unless verified JWT organization = bootstrap ID; existing data is preserved, not automatically reassigned to arbitrary users. Operators can explicitly reassign existing rows in a reviewed data migration if `bootstrap` is not the desired tenant; no silent reassignment in this migration.
- Bootstrap organization has no user membership created; tenant access still requires JWT + `organization_members` + `role_permissions`. Bootstrap organization itself grants no authorization.

## Validation

### Clean PostgreSQL

1. Create disposable PostgreSQL 15 DB.
2. Apply `ExistingSchemaBaseline`, `AddEnterpriseIdentity`, `AddPortfolioTenantOwnership`.
3. Verify original four + ten new + `__EFMigrationsHistory`.
4. Verify original four original columns unchanged before/after `AddPortfolioTenantOwnership`, except original `portfolios.organization_id` + `holdings.organization_id` additions; original `securities` + `daily_prices` unchanged.
5. `organization_id` exists `NO`, uuid; `organizations` `bootstrap`; FKs + indexes.
6. Both + Phase 4A IDs `20261207131024_ExistingSchemaBaseline`, `20261207131039_AddEnterpriseIdentity`, `20261208092502_AddPortfolioTenantOwnership`.
7. No `xmin` `ADD`, no `DROP`, no `TRUNCATE`, no `DELETE`, no `DROP TABLE`, no `DROP COLUMN`, no original `ALTER COLUMN` type changes.

### Alembic-existing PostgreSQL

1. Apply current Alembic `a07d950d5d9c` head.
2. Insert representative original data.
3. Insert `__EFMigrationsHistory`, `ExistingSchemaBaseline`, apply `AddEnterpriseIdentity`, then `AddPortfolioTenantOwnership`.
4. Snapshot + verify original table schema/data + original values; verify additive tenant columns + backfill + `organization_id` + FKs + indexes.
5. `portfolios` `value numeric(18,4)`, `holdings.quantity numeric(18,6)`, `avg_cost numeric(18,6)`, `weight numeric(10,6)`, etc. remain.
6. `alembic_version`, `__EFMigrationsHistory`, original `portfolios` / `holdings` data remain; existing four no data loss; inserted test rows are removed only from disposable verification DB, not migration.

### Up + down verification

Run `dotnet ef database update 20261208092502_AddPortfolioTenantOwnership ...`; verify. Reverse `dotnet ef database update 20261207131039_AddEnterpriseIdentity ...`; verify only newly added tenant FKs/indexes/columns removed; original schema + data remain; reapply if needed. **Reverse migration destroys any tenant backfill values on `organization_id`**; backup + explicit approval; prefer forward-fix in production. The generated rollback SQL has `DROP` for **newly added** constraints/indexes/columns only; no `DROP TABLE`, no original table or column.

## Backup + rollback

**Before applying in production:** `pg_dump` schema + data + record current `__EFMigrationsHistory`, test restore in disposable DB, verify FastAPI + .NET + existing tables, obtain explicit approval. Rolling back schema after new portfolios/holdings have been created in tenant-aware app version can lose only `organization_id`, not original portfolio/holding data; application must stop tenant-aware writes first. Restore backup or forward-fix. `bootstrap` organization inserted by migration remains on `Down` (migration `Down` doesn't delete it), safe because organization data isn't part of reverse generated script; it can be retained harmlessly. Remove `bootstrap` only after verifying no FK references + explicit approval. No rollback touches `securities`, `daily_prices`, original four columns, FastAPI, Python, frontend, Redis, or queues. Phase 4B not started.
