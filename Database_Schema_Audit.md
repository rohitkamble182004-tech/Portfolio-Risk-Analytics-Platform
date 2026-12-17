# Database Schema Audit (M0)

**Repository:** `Portfolio-Risk-Dashboard`, branch `wip/baseline`, commit `6d058e9 green baseline` (2026-12-17).
**Evidence rule:** all statements derived from files in `src/PortfolioRisk.Infrastructure/Persistence/`, `src/PortfolioRisk.Domain/`, and migration files under `src/PortfolioRisk.Infrastructure/Persistence/Migrations/` (excluding `node_modules/`, `obj/`, `bin/`, `.git/`).

## 1. Table Inventory (as migrated)

| Table | Key Columns / Constraints | Tenant Filter | Bootstrap / Seed |
|---|---|---|---|
| `portfolios` | `id`, `organization_id`, `name`, `description`, `base_currency`, `value`, `cost`, `total_gain_loss_pct`, `holdings_count`, `created_at_utc`, `updated_at_utc`, `xmin` (optimistic concurrency) | `entity.HasQueryFilter(e => _tenantContext.IsSystemContext || e.OrganizationId == _tenantContext.OrganizationId)` | Bootstrap org (slug `bootstrap`, role `owner`) seeded by `20261208092502_AddPortfolioTenantOwnership` (first user becomes `OrganizationOwner`) |
| `holdings` | `id`, `portfolio_id`, `ticker`, `asset_class` (free string default `equity`), `quantity`, `avg_cost`, `current_price`, `market_value`, `total_cost`, `total_gain_loss_pct`, `weight`, `created_at_utc`, `updated_at_utc`, `xmin` | same pattern on `portfolio_id` + organization scope | — |
| `securities` | `id`, `ticker`, `name`, `currency`, `exchange`, `asset_class`, `created_at_utc` | — | — |
| `daily_prices` | `id`, `ticker`, `date`, `open`, `high`, `low`, `close`, `volume`, `vwap`, `created_at_utc` | — | — |
| `organizations` | `id`, `name`, `slug`, `description`, `created_at_utc`, `updated_at_utc` | — | Bootstrap: slug `bootstrap` seeded by `20261208092502_AddPortfolioTenantOwnership` |
| `users` | `id`, `email`, `password_hash`, `security_stamp`, `concurrency_stamp`, `created_at_utc` | — | — |
| `organization_members` | `id`, `organization_id`, `user_id`, `role_id`, `joined_at_utc` | tenant-filtered on both `organization_id` and `user_id` | — |
| `roles` | `id`, `name`, `normalized_name`, `concurrency_stamp` | — | System roles: `SuperAdmin`, `Admin`, `Standard`, `Premium` (4 roles) |
| `permissions` | `id`, `name`, `normalized_name`, `concurrency_stamp` | — | — |
| `role_permissions` | `id`, `role_id`, `permission_id` | — | Links roles to permissions |
| `user_roles` | `id`, `user_id`, `role_id` | — | Links users to roles |
| `refresh_tokens` | `id`, `user_id`, `token_family_id`, `hashed_token` (64-char SHA-256), `revoked_at_utc`, `created_at_utc` | tenant-filtered on `user_id`; `TokenFamilyId == SessionId` enforced by auth service; `OnDelete(DeleteBehavior.Cascade)` from `Organization` | — |
| `audit_logs` | `id`, `user_id`, `action` (`AuditActions` enum), `entity_type`, `entity_id`, `organization_id`, `timestamp_utc`, `details` (JSON), `correlation_id` | tenant-filtered on `organization_id`; `BeginSystemContext/` `IgnoreQueryFilters()` in auth bootstrap paths | — |
| `idempotency_records` | `id`, `key`, `value`, `entity_type`, `entity_id`, `expires_at_utc`, `created_at_utc` | tenant-filtered on `organization_id` (implicit via user+org scope) | — |
| `invites` | `id`, `email`, `token`, `organization_id`, `role`, `status` (`open`/`used`/`expired`), `expires_at_utc`, `created_at_utc`, `used_at_utc` | tenant-filtered on `organization_id`; `OrganizationId` FK fixed from corrupt shadow `OrganizationId1` to explicit `HasForeignKey(e => e.OrganizationId).OnDelete(DeleteBehavior.Cascade).HasConstraintName("FK_invites_organizations_OrganizationId")` | — |
| `risk_calculations` | `id`, `portfolio_id`, `calculation_version`, `input_snapshot_hash`, `output_json`, `created_at_utc` | tenant-filtered on `portfolio_id` + organization scope | — |
| `risk_history` | `id`, `portfolio_id`, `risk_calculation_id`, `metric`, `value`, `recorded_at_utc` | tenant-filtered on `portfolio_id` + organization scope | seeded by `20261209120248_AddPhase4eRiskHistoryLimitsMonitoring` |
| `risk_limit_breaches` | `id`, `portfolio_id`, `risk_limit_id`, `triggered_at_utc`, `details` (JSON) | tenant-filtered on `portfolio_id` + organization scope | — |
| `simulation_jobs` | `id`, `portfolio_id`, `status`, `random_seed`, `inputs_json`, `outputs_json`, `created_at_utc`, `completed_at_utc` | tenant-filtered on `portfolio_id` + organization scope | — |
| `outbox_messages` | `id`, `type`, `state`, `payload_json`, `created_at_utc`, `processed_at_utc` | tenant-filtered; used for async command/event routing, bounded retry, DLQ | — |

## 2. Tenant Filter Pattern (consistent across tenant-owned entities)

```csharp
// PortfolioRiskDbContext.cs — applied via HasQueryFilter
entity.HasQueryFilter(e => _tenantContext.IsSystemContext || e.OrganizationId == _tenantContext.OrganizationId);
```

Entities with tenant filter (confirmed by grep):
- `portfolios`
- `holdings`
- `risk_calculations`
- `risk_history`
- `risk_limit_breaches`
- `simulation_jobs`
- `outbox_messages`
- `refresh_tokens`
- `audit_logs`
- `user_roles`
- `organization_members`
- `invites`
- `idempotency_records`

Explicit `BeginSystemContext(reason, actorUserId)` used for auth bootstrap paths, and `IgnoreQueryFilters()` used in permission/session checks where system-context bypass is required.

## 3. Money / Numeric Types (preserved from Alembic)

| Type | Precision | Usage |
|---|---|---|
| `numeric(18,4)` | 14 integer + 4 decimal | e.g. cost basis, per-share prices |
| `numeric(18,6)` | 12 integer + 6 decimal | e.g. portfolio values, allocations |
| `numeric(18,8)` | 10 integer + 8 decimal | e.g. highly precise risk outputs |

All money-type columns retain original Alembic column types from the baseline migration `20261207131024_ExistingSchemaBaseline`.

## 4. Indexes / Constraints (key ones)

| Index/Constraint | Table | Details |
|---|---|---|
| `PK_portfolios` | `portfolios` | primary key |
| `PK_holdings` | `holdings` | primary key |
| `PK_organizations` | `organizations` | primary key |
| `PK_users` | `users` | primary key |
| `UX_holdings_portfolio_id` | `holdings` | nonclustered index on `portfolio_id` |
| `UX_daily_prices_ticker_date` | `daily_prices` | unique constraint on `(ticker, date)` |
| `daily_prices_ticker_fkey` | `daily_prices` | foreign key to `securities.ticker` (nullable) |
| `IX_holdings_portfolio_id` | `holdings` | index on `portfolio_id` (supports tenant-scoped queries) |
| `FK_invites_organizations_OrganizationId` | `invites` | explicit cascade FK from earlier defect fix (was shadow `OrganizationId1`) |
| `uq_invite_token` (unique index on `token`) | `invites` | single-use token enforcement |

## 5. EF Model Snapshot State

- `PortfolioRiskDbContextModelSnapshot.cs` — regenerated from last clean generated Designer (Phase -1 repair: corrupt `20261215115223_AddInviteEntity*` pair removed, `dotnet ef migrations add TempSnapshot`, then deleted; clean migration `20261217073907_AddInviteEntity` created).
- `dotnet ef migrations has-pending-model-changes` → `"No changes have been made to the model since the last migration."`
- Never hand-edited; regeneration-only workflow enforced.
- Shadow property fix: root cause was `entity.HasOne<Organization>()` → fixed to `entity.HasOne(e => e.Organization).WithMany().HasForeignKey(e => e.OrganizationId).OnDelete(DeleteBehavior.Cascade).HasConstraintName("FK_invites_organizations_OrganizationId")`.

## 6. Shadow FK Fix (root cause & repair)

- **Root cause:** In `PortfolioRiskDbContext`, `entity.HasOne<Organization>()` created a shadow `OrganizationId1` property because the FK was not explicitly mapped.
- **Fix:** Changed to `entity.HasOne(e => e.Organization).WithMany().HasForeignKey(e => e.OrganizationId).OnDelete(DeleteBehavior.Cascade).HasConstraintName("FK_invites_organizations_OrganizationId")` in the Invite entity configuration.
- **Verification:** `dotnet ef migrations has-pending-model-changes` now reports no pending changes; the `OrganizationId` column is an explicit, non-shadow property.

## 7. Bootstrap / Seed Data

| Migration | seeded data |
|---|---|
| `20261208092502_AddPortfolioTenantOwnership` | Bootstrap organization (slug `bootstrap`), bootstrap user as `OrganizationOwner`, `OrganizationMember` with `role = owner`. No other orgs/roles/permissions seeded. |
| `20261207131039_AddEnterpriseIdentity` | `organizations`, `users`, `permissions`, `roles`, `role_permissions`, `user_roles`, `organization_members` — but **no role/permission seed rows**; registration calls `EnsureIdentitySeedAsync` when none exist. |
| `20261217073907_AddInviteEntity` | Invite table with explicit `OrganizationId` FK (fix from corrupt migration). |

No other bootstrap/seeding found in inspected migrations.

## 8. Defect List (Database Schema)

| ID | Existing implementation | Actual problem | Root cause | Business impact | Proposed fix | Files affected | Dependencies | Risk | Tests | Priority |
|---|---|---|---|---|---|---|---|---|---|---|
| **DB-01** | `PortfolioRiskDbContextModelSnapshot.cs` regenerated cleanly; no pending model changes | Snapshot was previously corrupted by hand-edit (shadow `OrganizationId1`); future hand-edit could reintroduce drift | Previous hand-edit of Designer snapshot | Broken schema migrations, incorrect FK constraints, silent tenant-isolation failure | Add CI gate `dotnet ef migrations has-pending-model-changes`; architecture test forbidding manual snapshot edits; regeneration-only workflow | `PortfolioRiskDbContextModelSnapshot.cs`, migrations dir, `.github/workflows/*` (new) | CI pipeline | High if drift reappears | `dotnet ef migrations has-pending-model-changes`; migration apply test on scratch PG | **P1** |
| **DB-02** | Tenant query filters on all tenant-owned entities (`HasQueryFilter`) | No explicit cross-tenant IDOR test suite in M0; permission checks exist but not formally verified for IDOR horizontal escalation | Permission logic structural; no test gap documented | Risk of undisclosed horizontal privilege escalation if new entity added without tenant filter | Add IDOR cross-tenant tests for every new tenant-owned entity; enforce `HasQueryFilter` on all new entities | `PortfolioRiskDbContext.cs`, all new entity repos | M1 multi-user security | Medium-high | Proposed IDOR test suite; existing 34 infra tests as baseline | **P0** |
| **DB-03** | Numeric types `numeric(18,4)`/`numeric(18,6)`/`numeric(18,8)` preserved from Alembic | No documentation of precision choices; future schema changes could conflate currency effects with investment return | Prototype equity-only model carried forward | Metrics can be misleading if precision drift changes P&L signals | Document precision policy; version any numeric changes with `calculation_version` bump; golden-before/golden-after | `PortfolioRiskDbContext.cs`, migration scripts, `docs/architecture/risk-methodology.md` | product/quant signoff; snapshot/versioning scheme | Medium if precision changes silently | Existing: none for precision policy. Proposed: unit tests for numeric rounding behavior. | **P1** |
| **DB-04** | No separate migration job in CI/CD; migrations applied by API startup (`Database.MigrateAsync` in composition root) | No enforced build/test/proto/frontend gates; no separate migration job; no documented production secret store or vulnerability scanning | Project in local/phase-evolution mode | Regressions can merge unnoticed; multi-replica startup migration races; secret handling undefined for production | Add CI pipelines that paste actual build/test/lint/proto/migration output; separate migration job; integrate secret manager and `dotnet list package --vulnerable`, `npm audit`, `pip-audit` | `.github/workflows/*` (new), Dockerfiles, `docs/architecture/operations-runbook.md` (new) | M9 | Medium-high | Pipeline logs; migration concurrency test; secret-scan check | **P1** |

## 5. Evidence Highlights (key line anchors)

- Table inventory + tenant filters: `src/PortfolioRisk.Infrastructure/Persistence/PortfolioRiskDbContext.cs`.
- Money numeric types: `20261207131024_ExistingSchemaBaseline` migration lines.
- Tenant filter pattern: grep `HasQueryFilter` across `PortfolioRiskDbContext.cs`.
- Shadow FK fix: `PortfolioRiskDbContext.cs` Invite configuration; `dotnet ef migrations has-pending-model-changes` output.
- Bootstrap seeding: `20261208092502_AddPortfolioTenantOwnership.cs`; `20261207131039_AddEnterpriseIdentity.cs`.
- Indexes/constraints: migration files `20261207131024_ExistingSchemaBaseline.cs`, `20261207131039_AddEnterpriseIdentity.cs`, `20261217073907_AddInviteEntity.cs`.