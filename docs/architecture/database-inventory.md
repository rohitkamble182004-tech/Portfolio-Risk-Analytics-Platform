# Database Inventory

**Engine:** PostgreSQL 15 (compose) / PostgreSQL 16 (test compose); async SQLAlchemy 2.0.30 + asyncpg; Alembic 1.13.1 migrations.
**Baseline verified:** `alembic upgrade head` on empty PostgreSQL 15 container succeeds; chain `ce43eb216db6` → `bb31fb453054` → `c38323b1784f` → `a1b2c3d4e5f6` → `a07d950d5d9c`. Baseline 155 tests run on SQLite `Base.metadata.create_all`, which masks migration drift.
**ORM:** `backend/app/models/portfolio.py`, `backend/app/models/market.py`, `backend/app/db/database.py`. **Repositories:** `backend/app/db/repositories.py`.
**No tenant, user, audit, risk-result, outbox, or risk-limit tables exist. No seed data.**

Column types below reflect Alembic migration source; ORM type where noted. `camelCase` in API responses comes from `CaseConversionMiddleware`, not DB.

---

## 1. Tables

### 1.1 `portfolios`

| Column | DB type | Nullable | Default | Keys / constraints | Notes |
|---|---|---|---|---|---|
| `id` | UUID | NOT NULL | app `uuid.uuid4` | PK | No server default in migration; SQLAlchemy `default=uuid.uuid4`. |
| `name` | VARCHAR(128) | NOT NULL | – | CHECK none | app validation `min_length=1,max_length=128`. |
| `value` | NUMERIC(18,4) | NOT NULL | **no server default** | CHECK none | Money-like "cost basis" snapshot; created as `0`; not auto-synced with holdings; PUT can set; `_to_out` reads it; `PortfolioSummary.value`. ORM `Mapped[float]`. **Currency semantics undefined**; `currency` separate; no FX. |
| `created_at` | TIMESTAMPTZ | NOT NULL | `now()` server | – | `DateTime(timezone=True)`. |
| `updated_at` | TIMESTAMPTZ | NOT NULL | `now()` server + SQLAlchemy `onupdate=func.now()` | – | No app `updated_at` set; relies on ORM. |
| `description` | TEXT | NULL | – | – | Added in `bb31fb453054`. |
| `currency` | VARCHAR(10) | NOT NULL | `'USD'` (migration default + ORM default); app always sends | CHECK none | Free string; no ISO-4217 validation; no FX. |
| `benchmark` | VARCHAR(100) | NULL | – | – | `c38323b1784f` widened 20→100; **migration `bb31fb453054` created it as VARCHAR(20)**; app `PortfolioCreate.benchmark` unchecked length. |

**Indexes:** PK on `id`. **No** index on `created_at`, `name`, `organization_id`. **No** `organization_id`. **No** `user_id`. **No** `deleted_at`. **No** optimistic concurrency token (no `version`, no `xmin` mapping, no `ETag`). **No** `CHECK (value >= 0)`. `Portfolio.holding_count` is a Python property, not a column. Relationship `holdings` `cascade="all, delete-orphan"`, `lazy="selectin"`; repo uses `selectinload`.

### 1.2 `holdings`

| Column | DB type | Nullable | Default | Keys / constraints | Notes |
|---|---|---|---|---|---|
| `id` | UUID | NOT NULL | app `uuid.uuid4` | PK | |
| `portfolio_id` | UUID | NOT NULL | – | FK `portfolios.id` `ondelete="CASCADE"` | **No explicit index** on `portfolio_id` (none created; PK doesn't help; cascade delete would scan); no `organization_id`. |
| `ticker` | VARCHAR(10) | NOT NULL | – | CHECK none; no unique per portfolio | Stored upper-case only because `HoldingIn.normalize` uppercases (used for both POST holding and PUT holdings); `PUT` uses `HoldingIn`. **No duplicate-ticker check**; `PortfolioService.add_holding` appends blindly. Real-world symbols >10 chars unsupported. |
| `quantity` | NUMERIC(18,6) | NOT NULL | no server default | CHECK none (app `gt=0`) | **Initial schema nullable; `a07d950d5d9c` sets NOT NULL without backfill.** ORM `Mapped[float]`. Shorts (`quantity<0`) not supported app-level; DB would allow. Fractional up to 6 dp. |
| `avg_cost` | NUMERIC(18,6) | NOT NULL | no server default | CHECK none (app `gt=0`) | **Added `a1b2c3d4e5f6` nullable; `a07d950d5d9c` sets NOT NULL without backfill.** `avg_cost`, not `avg_price`; monetary per unit; **currency = portfolio currency implicitly; no FX**. |
| `asset_class` | VARCHAR(50) | NOT NULL | `'equity'` server + ORM | CHECK none | Free string; frontend enum broader; `a1b2c3d4e5f6` VARCHAR(32)→`a07...` 50. |
| `weight` | NUMERIC(10,6) | NOT NULL | `'0'` server (added `a1b2c3d4e5f6`); ORM `default=0` | CHECK none; no requirement Σ=1 | Comment in migration says server-computed; **app never persists actual weight**; responses recompute. Values inserted `0`. Could hold stale/arbitrary data. |

**Indexes:** PK `id`. **No** `(portfolio_id, ticker)`, no `(portfolio_id, id)`, no `portfolio_id` index. **No** audit columns (`created_at`,`updated_at`,`created_by`,`updated_by`). **No** optimistic concurrency. **No** soft delete. **No** `instrument_id`. 

### 1.3 `securities`

| Column | DB type | Nullable | Default | Keys | Notes |
|---|---|---|---|---|---|
| `ticker` | VARCHAR(10) | NOT NULL | – | PK | Case not normalized in DB; app uppercases only `HoldingIn`. |
| `name` | VARCHAR(256) | NULL | – | – | |
| `exchange` | VARCHAR(32) | NULL | – | – | |
| `currency` | VARCHAR(8) | NOT NULL | ORM `default="USD"`; **no DB server default in migration** | – | No FX; instrument currency not used in portfolio math. |
| `last_synced_at` | TIMESTAMPTZ | NULL | – | – | |
| `prices` relationship | `DailyPrice[]` | – | cascade delete-orphan ORM | FK from `daily_prices.ticker` `ondelete=CASCADE` | ORM `back_populates`. |

**Indexes:** PK `ticker`. **App code does not insert `securities`; `daily_prices` requires `securities.ticker` FK**, so any direct `daily_prices` insert needs matching security row. **No** `organization_id` — market data shared across tenants by design in current single-tenant schema; would need review.

### 1.4 `daily_prices`

| Column | DB type | Nullable | Default | Keys / constraints | Notes |
|---|---|---|---|---|---|
| `id` | INTEGER | NOT NULL | autoincrement | PK | |
| `ticker` | VARCHAR(10) | NOT NULL | – | FK `securities.ticker` `ondelete=CASCADE`; `UNIQUE(ticker,date)` | `unique(ticker,date)` also supplies a leading-`ticker` index. |
| `date` | DATE | NOT NULL | – | part of `UNIQUE(ticker,date)` | |
| `open` | FLOAT (double) | NULL | – | – | Binary float; not `Numeric`. |
| `high` | FLOAT | NULL | – | – | |
| `low` | FLOAT | NULL | – | – | |
| `close` | FLOAT | NOT NULL | – | CHECK `close>0` none | **No positive-price check; `log_returns` would drop inf/NaN at analytics boundary.** |
| `volume` | FLOAT | NULL | – | – | |
| `adj_close` | FLOAT | NULL | – | – | **Market data fetch uses adjusted close into `close` in Redis; `daily_prices.adj_close` unused.** |
| `security` relationship | | | | `ForeignKey("securities.ticker")` | |

**Indexes:** PK `id`; `UNIQUE(ticker,date)`. **No** standalone `date`, `created_at`, `ticker+date desc`, `adj_close`. **`PortfolioService.get_portfolio_analytics` reads `daily_prices` ordered by ticker,date but nothing populates it; `MarketDataService` caches in Redis instead.** No `organization_id`; market data shared. No tenant scoping.

### 1.5 Alembic bookkeeping
`alembic_version` table created by Alembic (`version_num` PK VARCHAR(32)). Current head `a07d950d5d9c`.

---

## 2. Entity relationships

```
portfolios 1───N holdings            (holdings.portfolio_id → portfolios.id, CASCADE)
securities 1───N daily_prices        (daily_prices.ticker → securities.ticker, CASCADE; unique ticker+date)
holdings  *───1 instrument?          (NONE; holdings.ticker is a loose string, not FK to securities.ticker)
portfolio *───1 organization?        (NONE)
portfolio *───1 owner/user?         (NONE)
holding   *───1 portfolio_member?   (NONE)
risk_calculation → portfolio        (NONE — risk results are not persisted)
audit_log → actor/portfolio        (NONE)
outbox_message                       (NONE)
```

No `organization`, `organization_member`, `user`, `role`, `permission`, `user_role`, `role_permission`, `refresh_token`, `portfolio_member`, `instrument` (securities is a partial instrument but unused), `risk_calculation`, `risk_metric`, `risk_limit`, `stress_scenario`, `simulation_job`, `audit_log`, `outbox_message`, `idempotency_record`.

---

## 3. Existing migrations (chronological, `alembic/versions/`)

1. **`ce43eb216db6` "init"** — root revision; no-op `upgrade`/`downgrade`. `down_revision=None`. Created `2026-05-04`. (Stray untracked `__pycache__/95c440885f56_add_portfolio_metadata.cpython-312.pyc` exists on disk; no source revision `95c440885f56` in repo; Alembic only scans `.py`. `__pycache__/bb31fb453054...` etc. are caches.)
2. **`bb31fb453054` "initial_schema"** (revises `ce43eb216db6`; created 2026-06-07) — creates `portfolios`, `holdings`, `securities`, `daily_prices`.
   - `portfolios`: `id`,`name`,`value NOT NULL`,`created_at`,`updated_at`,`description`,`currency NOT NULL`,`benchmark VARCHAR(20)`; PK id. **No server default for `value`.**
   - `holdings`: `id`,`portfolio_id`,`ticker`,`weight NOT NULL`, `quantity` **nullable**, FK CASCADE, PK. (No `avg_cost`,`asset_class`.)
   - `securities`: `ticker`,`name`,`exchange`,`currency NOT NULL`,`last_synced_at`. 
   - `daily_prices`: `id`,`ticker`,`date`,`open`,`high`,`low`,`close NOT NULL`,`volume`,`adj_close`, FK CASCADE, PK id, UNIQUE(ticker,date). 
   - **Downgrade** drops tables (would drop shared market data!). 
3. **`c38323b1784f` "increase benchmark length"** — `benchmark` VARCHAR(20)→VARCHAR(100). 
4. **`a1b2c3d4e5f6` "add_holding_cost_basis_fields"** (created 2026-07-04; repo `a1b2c3d4e5f6`) — add `avg_cost NUMERIC(18,6)` **nullable**; add `asset_class VARCHAR(32) NOT NULL DEFAULT 'equity'`; `weight` server_default `'0'`. 
5. **`a07d950d5d9c` "add holding avg_cost and asset_class"** (revises `a1b2c3d4e5f6`) — `quantity` nullable→NOT NULL **without backfill**; `avg_cost` nullable→NOT NULL **without backfill**; `asset_class` VARCHAR(32)→VARCHAR(50); `weight` `existing_nullable=False`. Downgrade reverses `quantity`,`avg_cost` to nullable; `asset_class`→32.

**Alembic `env.py`:** async `async_engine_from_config`, `target_metadata=Base.metadata`, `config.sqlalchemy.url` **overwritten from `Settings.database_url`** (`%`→`%%`), `render_as_batch` not set, no `compare_type`, no `compare_server_default`, no naming convention for constraints, no multi-tenant schemas. `alembic.ini` `sqlalchemy.url` placeholder `postgresql+asyncpg://postgres:postgres@db:5432/portfolio_risk` is overridden. Offline mode supported. `script_location=alembic`. 

**Drift:** ORM `Holding.ticker` `String(10)`; ORM `Portfolio.value` `Numeric(18,4)`; ORM `Holding.quantity`/`avg_cost` `Numeric(18,6)`; ORM `Holding.asset_class` `String(50)`; ORM `Portfolio.currency` `String(10)`; ORM `Portfolio.benchmark` `String(100)`; ORM `Security.currency` `String(8)`. Migration `portfolios.currency` VARCHAR(10); `securities.currency` VARCHAR(8); both NOT NULL without DB `server_default`; ORM `default=`. **Migration `bb31fb453054` `portfolios.currency` NOT NULL no server_default; app sets `currency`.** ORM `description` etc match. Baseline test on SQLite wouldn't catch.

---

## 4. Ownership assumptions

- **No tenant/user ownership in current schema.** Every portfolio and holding is globally visible; `GET /portfolios` returns all rows; `GET/PUT/PATCH/DELETE /portfolios/{id}` do not check an owner; holdings keyed only by `portfolio_id`. `organization_id`/`user_id` must be added to tenant-owned entities per target.
- `portfolio_id` in requests is trusted; no caller identity check; no `PortfolioMember`. `portfolio.value` `created_at` `updated_at` `name` etc. have no actor.
- **Market data (`securities`,`daily_prices`)** currently global; `Redis` price cache keys `prices:{ticker}:{lookback}` have no tenant scope; appropriate for shared market data but not for tenant-specific instruments; must re-evaluate.
- No `holding_count` column; `value` not recalculated; `weight` not recalculated in DB. `updated_at` relies on SQLAlchemy `onupdate`, not `Clock`, no explicit `updated_by`.
- **Portfolio deletion** hard-delete cascades holdings; no audit trail; risk results not retained anyway.

---

## 5. Financial data types & semantic gaps

| Field | Current | Required/target |
|---|---|---|
| `portfolio.value`, `holding.avg_cost`, `holding.quantity` | `NUMERIC` persisted; **`float` in Python API/domain; no `Decimal`** | `decimal` persisted + boundary validation; `Decimal` in domain; clear semantic per field (stored price vs quantity vs market value vs return vs rate vs percentage); currency explicit; no binary floating point for persisted money. |
| `holding.avg_cost` | per-unit cost; positive; no `cost_currency` | currency = portfolio currency unless FX introduced; document. |
| `portfolio.currency` | string; no conversion | single-currency per portfolio; no FX; validate ISO-4217; `market_value` in portfolio currency only if instrument currency matches. |
| `daily_prices.open/high/low/close/volume/adj_close` | `Float`; unused | `Numeric` for price; `volume` numeric; `adj_close` pipeline; source; `as_of`. |
| Timestamps | TZ-aware `DateTime(timezone=True)` for portfolio; `Date` for market | `DateTimeOffset` UTC; `CreatedAt`,`UpdatedAt`,`CreatedBy`,`UpdatedBy`. |
| IDs | UUID for portfolio/holding; `ticker` string PK for security; int `daily_prices.id` | UUID where compatible; instrument id. |
| Risk results | **none** | `RiskCalculation`, `RiskMetric`, `CalculationInputSnapshot`/normalized request hash; `EngineVersion`; `CalculationVersion`; `Warnings`; `CorrelationId`; `RequestId`; `OrganizationId`; `PortfolioId`; `CreatedBy`. |
| Rounding | computed in double; `sample_paths` rounds output dollar paths to 2dp (presentation); `risk_key` weights `.4f` **key truncation** | rounding only at presentation; don't round cache keys. |

---

## 6. Schema risks & migration issues (for target EF Core strategy)

1. **Populated-database migration failure:** `a1b2c3d4e5f6` adds nullable `avg_cost`; `a07d950d5d9c` sets `avg_cost` + `quantity` NOT NULL **without backfill**. On a DB with existing holdings, `alembic upgrade head` would fail. Fresh DBs fine. Also `a1b2c3d4e5f6` `asset_class` server_default retained after NOT NULL (fine); `quantity` pre-existing nulls would fail.
2. **No backfill / no `server_default`** for `avg_cost`; `portfolios.value` no server default; `securities.currency` no server default; raw inserts need explicit values. 
3. **No naming convention** for PK/FK/CK/UQ; generated names DB defaults; EF Core must not attempt to rename/drop existing constraints blindly.
4. **No `updated_at` trigger**; relies on ORM `onupdate`; raw SQL updates don't bump. 
5. **No constraints** for `quantity>0`, `avg_cost>0`, `value>=0`, weights Σ=1, currency format, ticker case, asset_class enum, price positivity; app-level only where present.
6. **Duplicate holdings** per portfolio+ticker allowed; aggregation needed before risk calc; frontend aggregates, backend doesn't; `_align_weights` dict `ticker_w` would *silently collapse* duplicate tickers in risk requests keeping last weight while `portfolio_returns` dot would receive misaligned weights if duplicates were passed directly. 
7. **Ticker length VARCHAR(10)**; real symbols, ISINs, crypto pairs longer; holdings + securities both 10; `HoldingIn.max_length=10`.
8. **`holdings.weight` stale**; column exists but not synced; risk calc recalculates; summary `holding_count` only. 
9. **`portfolio.value` not market value; not cost basis from holdings**; created `0`; `_to_out` calls it cost basis; `PortfolioService.get_portfolio_analytics` uses it for `cost_basis` even though holdings carry `avg_cost`. `_to_out` separately computes real cost basis from holdings. 
10. **`PUT` full replace doesn't update `description`,`currency`,`benchmark`**; claimed "full replace"; `PortfolioIn` can't supply them anyway; repo only `name`,`value`,holdings. 
11. **Full replace `PUT` `value` required** but frontend wouldn't send; PUT currently broken from frontend.
12. **Missing `ON DELETE` + FK for holdings→instrument**; `ticker` loose; market data ticker matching case-sensitive in `daily_prices` queries.
13. **No `organization_id` propagation**; target must add tenant-safe repositories + EF global query filters + cross-tenant tests; consider PostgreSQL RLS.
14. **No `RiskCalculation` snapshot**; results can't be reproduced; market data is time-varying (yfinance adjusted close revised); `daily_prices` unused; no `as_of`, `data_version`, `calculation_version`, `engine_version`, `random_seed` recorded. 
15. **No outbox/events**; no `IdempotencyRecord`; no `SimulationJob`; no `RiskLimit`; no `StressScenario`; no `AuditLog`. 
16. **Tests run on SQLite** in baseline which can't verify Postgres `NUMERIC`, `UUID`, `TIMESTAMPTZ`, CASCADE, checks, migration reversibility; `docker-compose.test.yml` PostgreSQL test path exists but wasn't run. Baseline ran `alembic upgrade head` on fresh PostgreSQL 15 in a scratch container successfully.
17. **`portfolio.holdings` `remove`** uses collection replacement; `delete-orphan`; OK; no `session.commit` in service relying on `get_db`. 
18. **`case_conversion`** would rename keys inside `ctx` payloads in FastAPI errors; unrelated to DB. 
19. **Scale:** `holdings.portfolio_id` no index; `daily_prices` no `date` index; `portfolios.created_at` no index; `daily_prices` volume Float; `NUMERIC(18,4)` money too coarse for some instruments; `quantity` scale 6. 
20. **Time source:** server `now()`, SQLAlchemy `func.now()`, app `date.today()`, test fixtures; no injected `Clock`. 

---

## 7. Recommended incremental EF Core adoption (no rewriting current tables)

1. **Create a new `PortfolioRiskDbContext` pointing at the existing `portfolios`,`holdings`,`securities`,`daily_prices`.** Map current types precisely; preserve table/column names; no renames; `numeric`,`text`,`uuid`,`timestamptz`, `varchar`. 
2. **Adopt existing Alembic-applied schema first;** do not run EF `EnsureCreated`. New migrations are *additive*: add `organization_id` (nullable → backfill → NOT NULL with default tenant), `user_id`, `created_by`, `updated_by`, `version`, new tables. 
3. Keep FastAPI running against the same DB (strangler); ASP.NET additive endpoints read same `portfolios`/`holdings`. 
4. Normalize `holdings.avg_cost` + `quantity` + `asset_class` + `ticker`. `holdings.weight` leave as-is or sync in later phase. 
5. Backfill `portfolio.value` from Σ(holding.quantity × holding.avg_cost) in a reviewed migration or leave; document semantic change first (**never silently change financial behavior**). 
6. Fix populated-DB migration issues only in a new migration; never edit already-applied `a1b2c3d4e5f6`/`a07d950d5d9c` in place.
