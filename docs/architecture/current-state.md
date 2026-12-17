# Current State — Portfolio Risk Analytics Platform

**Phase 0 audit.** Repository audited at commit `062e25f` (branch `main`, clean working tree).
Local checkout: `C:\Users\hp\Desktop\Portfolio-Risk-Dashboard`.
Git remote: `https://github.com/rohitkamble182004-tech/Portfolio-Risk-Analytics-Platform.git`.
This document records *evidence from reading the source*; nothing here was inferred without checking the repository.

---

## 1. Actual repository tree summary

```
Portfolio-Risk-Dashboard/
├── README.md                      # 11-line marketing blurb: FastAPI + Next.js + Docker + PG + Redis + MC + VaR/CVaR + stress testing
├── .gitignore
├── backend/                       # FastAPI + SQLAlchemy(async) + Alembic + Redis; Python 3.12 venv committed on disk (gitignored)
│   ├── Dockerfile                 # multi-stage python:3.12-slim, non-root, HEALTHCHECK /health, CMD uvicorn
│   ├── .dockerignore
│   ├── .env                       # local env (gitignored); placeholders inspected by key name only
│   ├── alembic.ini
│   ├── alembic/
│   │   ├── env.py                 # async Alembic; reads Settings.database_url; imports all models
│   │   ├── script.py.mako
│   │   └── versions/
│   │       ├── ce43eb216db6_init.py            # empty no-op revision (root)
│   │       ├── bb31fb453054_initial_schema.py  # portfolios, holdings, securities, daily_prices
│   │       ├── c38323b1784f_increase_benchmark_length.py   # benchmark 20→100
│   │       ├── a1b2c3d4e5f6_add_holding_cost_basis_fields.py  # avg_cost, asset_class; weight server_default 0
│   │       └── a07d950d5d9c_add_holding_avg_cost_and_asset_class.py  # NOT NULL alters; asset_class 32→50
│   ├── docker-compose.yml         # app + db(postgres:15) + redis(redis:7); app runs `alembic upgrade head` + uvicorn --reload
│   ├── docker-compose.test.yml    # db_test(postgres:16-alpine) + app_test pytest on port 5433
│   ├── pyproject.toml             # only [tool.pytest.ini_options]; asyncio_mode=auto
│   ├── requirements.txt           # fastapi 0.111, uvicorn, pydantic 2.7, numpy 1.26.4, pandas 2.2.2, scipy 1.13, yfinance, redis 5, SQLAlchemy 2.0, asyncpg, alembic, structlog, tenacity, httpx...
│   ├── requirements-dev.txt       # pytest 8.2, pytest-asyncio, pytest-cov, ruff, mypy, factory-boy, faker, aiosqlite, pre-commit
│   └── app/
│       ├── main.py                # FastAPI app factory, CORS, CaseConversionMiddleware, timing, global exception handler, routers, /health
│       ├── config.py              # pydantic-settings; env; CACHE TTLs; market-data fallback; confidence validators
│       ├── analytics/             # pure NumPy/Pandas/SciPy calculation modules
│       │   ├── returns.py         # simple_returns, log_returns, portfolio_returns, annualized_return, cumulative_returns, cagr, rolling_returns
│       │   ├── volatility.py      # historical, EWMA, Parkinson, rolling, portfolio volatility
│       │   ├── covariance.py      # sample, EWMA, Ledoit-Wolf(optional sklearn), correlation, Cholesky(+ridge), correlated normals
│       │   ├── var.py             # historical_var, parametric_var, var_from_simulations
│       │   ├── cvar.py            # historical_cvar, parametric_cvar, cvar_from_simulations
│       │   ├── monte_carlo.py     # run_simulation (correlated Normal shocks, arithmetic compounding), simulation_summary, sample_paths
│       │   └── sanitize.py        # sanitize_numeric NaN/Inf scrubbing
│       ├── api/v1/
│       │   ├── portfolio.py       # /api/v1/portfolios CRUD + holdings + analytics
│       │   ├── risk.py            # POST /api/v1/risk/metrics, GET /api/v1/risk/methods
│       │   └── simulation.py      # POST /api/v1/simulation/run, GET /api/v1/simulation/defaults
│       ├── cache/redis_client.py  # async redis-py; cache_get/cache_set/cache_delete/cache_delete_pattern; key builders
│       ├── db/
│       │   ├── database.py        # async engine, session factory, get_db (commit on success), Base
│       │   └── repositories.py    # PortfolioRepository
│       ├── middleware/case_conversion.py  # recursive camelCase→snake_case in, snake_case→camelCase out (JSON only)
│       ├── models/
│       │   ├── portfolio.py       # Portfolio, Holding
│       │   ├── market.py          # Security, DailyPrice (not populated by app code)
│       │   └── holding.py         # re-export
│       ├── schemas/               # Pydantic v2 DTOs (portfolio, risk, simulation)
│       ├── services/
│       │   ├── market_data_service.py  # yfinance provider + Redis cache + retries + synthetic fallback (dev); price alignment
│       │   ├── portfolio_service.py    # CRUD + market-value enrichment + analytics (+ NaN/Inf scrubbing)
│       │   ├── risk_service.py         # VaR/CVaR + auxiliary metrics + cache; _sharpe/_sortino/_max_drawdown
│       │   └── simulation_service.py   # Monte Carlo orchestration + cache + chart sampling
│       ├── utils/                 # helpers (normalize_weights, stable_hash...), date_utils (trading calendar)
│       └── tests/                 # 155 passing tests baseline; unit + integration; conftest (SQLite or PG; sample fixtures; mock market data)
└── frontend/                      # Next.js 16 (pages router), React 18, TypeScript strict; app name "RiskLens"
    ├── package.json               # next ^16.2.4, react 18, axios, recharts; jest + ts-jest + testing-library; scripts
    ├── next.config.js             # rewrites /api/*→$NEXT_PUBLIC_API_URL/api/v1/*; security headers; optional analyzer
    ├── .env.local                 # NEXT_PUBLIC_API_URL=<remote render backend> (gitignored); NOT NEXT_PUBLIC_API_BASE_URL
    ├── pages/
    │   ├── index.tsx              # Dashboard
    │   ├── portfolio.tsx          # Portfolio detail + create; tabs holdings/risk/allocation/performance
    │   ├── risk/var.tsx           # VaR/CVaR + risk metrics
    │   ├── risk/stress.tsx        # Stress testing page — purely client-side mock scenarios + random impacts
    │   ├── simulation.tsx         # Monte Carlo
    │   └── settings.tsx           # Simulation defaults + display + info
    ├── components/                # Layout (AppShell, Footer); dashboard; portfolio (cards/charts/dialogs/tables/tabs); risk (var + stress); simulation
    ├── hooks/                     # usePortfolio(List/Mutations), useRiskMetrics(Page), useSimulation(Page), useStressPage, useDashboardPage, useSettingsPage, useApi
    ├── services/
    │   ├── apiClient.ts           # axios; retries(2) on network/5xx/timeout; error normalization; baseURL
    │   ├── portfolioApi.ts
    │   ├── riskApi.ts
    │   └── simulationApi.ts
    ├── types/                     # portfolio, risk, simulation (mixed snake/camel; some stale fields)
    ├── utils/dataAdapter.ts       # defensive normalization; safeNumber/safeString; holdings/portfolio normalization
    ├── __tests__/                 # 66 tests baseline — currently cannot run; many stale tests
    └── __mocks__/styleMock.ts
```

No `docs/`, no root `docker-compose.yml`, no `.env.example`, no `.github/workflows`, no CI/CD pipeline, no `LICENSE`, no backend `README`. Committed artifacts include `frontend/tsconfig.tsbuildinfo`, `backend/.pytest_cache`, `backend/venv/`, `frontend/node_modules/` on disk (gitignored); `backend/.env` and `frontend/.env.local` exist on disk (gitignored; **backend/.env contains a repo-local credential which was previously flagged in `app/config.py` comments as committed; it is gitignored in the current tree but must be treated as compromised**). No secrets were read into output; keys were checked by name only. No `python-risk-engine/`, no `src/PortfolioRisk.*`, no `contracts/proto`, no RabbitMQ, no outbox, no EF Core. No seed data or fixture CSVs; tests build synthetic data in code.

---

## 2. Existing frontend architecture

- **Framework:** Next.js **16.2.6** (installed; package.json allows ^16.2.4), **pages router** (not app router), React 18.3, TypeScript 5.5 strict, Tailwind + styled-jsx + global CSS, Recharts. Build verified: `npm run build` ✓ (8 routes generated); app source `tsc --noEmit` has no errors in non-test files.
- **Routes:** `/`, `/portfolio`, `/risk/var`, `/risk/stress`, `/simulation`, `/settings`, plus `/portfolio?id=`, `/portfolio?new=true`, `/simulation?portfolioId=`, `/risk/var?id=`.
- **Data flow:** components → hooks (`usePortfolio*`, `useRiskMetrics`, `useSimulation`, `useDashboardPage`, `useStressPage`, `useSettingsPage`, `useRiskMetricsPage`, `useSimulationPage`, `usePortfolioPage`, `useRiskMetricsPage`) → services (`portfolioApi`, `riskApi`, `simulationApi`) → singleton axios `apiClient`.
- **Base URL:** `process.env.NEXT_PUBLIC_API_BASE_URL ?? "https://portfolio-risk-analytics-platform.onrender.com/api/v1"` (hardcoded remote fallback, committed). **Mismatch:** `frontend/.env.local` and Next rewrites use `NEXT_PUBLIC_API_URL`, which `apiClient` never reads. `NEXT_PUBLIC_API_URL` currently points at the hosted Render backend. Unless `NEXT_PUBLIC_API_BASE_URL` is set, local traffic goes to the remote deployed API. Next `rewrites()` `/api/*` proxy is not used by `apiClient` (which prefixes absolute base URLs).
- **Casing:** backend `CaseConversionMiddleware` converts JSON keys camelCase↔snake_case; frontend sends mostly snake_case request keys for risk/simulation (middleware passes them through; `camel_to_snake` is idempotent), sends `avgCost`/`assetClass` for holdings, receives camelCase responses.
- **Authentication:** none. No login/signup, no session, no token issuance. `apiClient` will attach `Authorization: Bearer <localStorage.risklens_token>` if anything ever sets `risklens_token`, but nothing in the repo sets it; backend ignores `Authorization`. No refresh token, no CSRF, no user/tenant context. `withCredentials:false`. Client-set `X-Request-ID`, `X-Client` headers are not read server-side. `risklens_token` in browser local storage would violate the "no refresh tokens in browser local storage" rule only if refresh tokens were stored; currently *access* token read from local storage would also violate secure token posture in target.
- **Error handling:** `ApiClientError{status,message,code,detail}`; message extraction `detail.msg ?? detail ?? message`; FastAPI `detail` arrays are not flattened well; `useRiskMetrics` checks `err.detail.includes(...)`. Retry-on-5xx/network retries also retry **POSTs**, including create/add-holding/run-simulation — no idempotency keys, possible duplicate effects. Some components additionally render `safeNumber(...)` zeros for missing data, masking backend `null`s.
- **Currently-called-but-not-implemented endpoints:** `POST /portfolios/{id}/refresh`, `GET /portfolio(s)/{id}/export` (CSV; `portfolioApi.refreshPrices`, `portfolioApi.exportCsv`; called from `usePortfolioPage.handleRefreshPrices`, `portfolioApi.exportCsv` consumers) — backend has no matching routes. `portfolioApi.update` uses **PUT with only metadata**, but backend PUT `PortfolioIn` requires `name`, `holdings`, `value`; currently no in-app caller, but service contract is broken. `portfolioApi.create` types say `Portfolio` but backend POST returns `PortfolioCreateResponse`. `GET /portfolios` type `PortfolioSummary` in frontend doesn't match backend `PortfolioSummary` (backend `holding_count`/`value` vs frontend `holdingsCount`/`totalValue`/`totalCost`/...); masked because `usePortfolioList` fetches full portfolios per id. `SimulationDefaults` type uses snake_case but backend returns camelCase `numSimulations`/`maxSimulations`/`timeHorizon`/`confidenceLevel`; `useSimulationPage`/`useSettingsPage` read snake_case keys, so server defaults silently fall back to client constants (5000/100000/252/0.95). `Holding` type has `avg_Cost`, `asset_Class`, required `name`, etc. while backend sends `avgCost`, `assetClass`; `dataAdapter.normalizeHolding` reads `assetClass`/`avgCost` anyway.
- **Stress testing:** `/risk/stress` has 5 hardcoded scenarios (`market_crash`, `rate_hike`, `sector_shock`, `vol_spike`, `liquidity_crisis`); `handleRunScenario` computes `lossAmount = totalValue * -(impact/100)`, `lossPct`, and per-holding `impactPct` scaled by `0.7 + Math.random()*0.6`. **No backend call; results are random client-side mocks; scenario `parameters` are never used.** A `MarketTickerBar` on the dashboard shows hardcoded prices. `PerformanceTabContent` is "coming soon". No auth.
- **Settings:** reads only `/simulation/defaults`; display/simulation settings are local React state; nothing persists.

## 3. Existing backend architecture

- **Framework:** FastAPI 0.111 + Uvicorn; async SQLAlchemy 2.0 (asyncpg PostgreSQL; aiosqlite in tests); Pydantic v2; structlog; tenacity retries; SciPy/NumPy/Pandas quantitative core. App factory `create_app()`.
- **Prefix:** `settings.api_prefix = /api/v1`. Routers: `portfolio`, `risk`, `simulation`. `/health`. Swagger `/docs` + `/redoc` when `environment != production`; `/openapi.json` remains registered in production (only `docs_url`/`redoc_url` are disabled); OpenAPI snapshot captured at baseline (14 paths).
- **Middleware:** `CaseConversionMiddleware` (recursive key case translation for JSON in/out; rewrites error bodies; skips `/docs`,`/redoc`,`/openapi.json`,`/health`; leaves non-JSON; **rewrites arbitrary dict keys** incl. nested keys); `X-Process-Time`; CORS (`allow_origins=settings.allowed_origins`, `allow_credentials=true`, `allow_methods=["*"]`, `allow_headers=["*"]`); global `Exception` handler returning `{"detail":"Internal server error"}` + logged traceback; no correlation ID; no rate limit; no request-size limits; no security headers; no `X-Request-ID` echo. FastAPI `HTTPException` shapes `{"detail": ...}`; validation errors `{"detail":[{loc,msg,type,input,ctx}...]}`; domain `ValueError` from services mapped by routers to 422 `{"detail": msg}`; any other exception → 500.
- **Services:**
  - `PortfolioService` — CRUD; `_to_out` enriches holdings with `get_latest_prices` (10s timeout, failure → unpriced); computes `market_value`, `weight`, `gain_loss`, `gain_loss_pct`, `pnl`, `return_pct`, `value`(cost basis snapshot); `get_portfolio_analytics` — **separate, inconsistent analytics**; `add_holding`/`update_holding`/`remove_holding`; `create_portfolio`; `update_portfolio` (PUT replace); `patch_portfolio`; `delete_portfolio`. `_repo.session` accessed directly. Scrubbing `sanitize`-like checks convert NaN/Inf → 0 / `None`.
  - `RiskService.compute_risk_metrics` — cache-aside; prices `lookback_days`; **log returns**; weights `_align_weights` re-normalized over tickers with data; `sample_covariance` or `ewma_covariance`; **historical VaR/CVaR** unless `method==parametric`; **`monte_carlo` silently computed as historical** while `VaRResult.method` echoes `monte_carlo`; `/risk/methods` advertises `monte_carlo`. Auxiliary `_sharpe`, `_sortino`, `_max_drawdown`, `annualized_return`, `historical_volatility`, `correlation_from_covariance`; `beta=None`. `sanitize_numeric` scrubs output; required VaR/CVaR fields fall back to `0.0`, optional to `None`. **No risk-result persistence.**
  - `SimulationService.run` — cache-aside (skipped when `random_seed` set); prices; log returns; `mean_ret` NaN→0; `sample_covariance`; `run_simulation`; `simulation_summary`; `sample_paths(50)`; `sanitize_numeric(...,default=0.0)`. **Synchronous inside HTTP request**; no async job; `num_simulations` ≤ `max_simulations`; max 100k; no queue.
  - `MarketDataService` — `get_prices` (per-ticker concurrent fetch; failures logged; tickers without data omitted; `dropna(how="all")`; column completeness handled inside `log_returns`); `get_latest_prices`; Redis price cache; **yfinance** (`auto_adjust=True`, `Close`, `.iloc[-lookback_days:]`, `pd.bdate_range`, retries ×3 exponential); `start = today - lookback*1.5`; `end=today`. **Synthetic deterministic GBM fallback** per ticker when provider fails *and* `market_data_fallback_enabled` (default **true**; force-disabled when `environment=production`); synthetic series is *not* flagged in responses. `_generate_synthetic_prices` uses `abs(hash(ticker))` (Python string hash randomization → not stable across processes!) Seeded `np.random.default_rng(seed)`. `alpha_vantage` enum accepted but **not implemented** (`_fetch_from_provider` always uses `_yfinance_download`; `alpha_vantage_api_key` unused). `market_data_provider` value other than yfinance has no effect.
- **Persistence:** SQLAlchemy `PortfolioRepository`; `get_db` commits at end; `Portfolio`, `Holding`. `Portfolio.value` (Numeric(18,4)) created as `0`; not kept in sync with holdings; only PUT sets it; `_to_out` calls it cost basis. `holdings.weight` written as 0 on insert; recalculated for responses but **not persisted**. `holdings.avg_cost`, `quantity` Numeric(18,6); **binary floats used in Python arithmetic**; persisted `Numeric` only at rest. `HoldingIn.quantity`/`avg_cost` `float` `gt=0`; `ticker` `str` max_length=10; `asset_class` free string; `Portfolio.currency` free string; no FX; portfolio `currency` metadata only. Holdings/portfolios have no `organization_id`/`user_id`. `DailyPrice`/`Security` tables exist but **nothing reads/writes them except `PortfolioService.get_portfolio_analytics` reads `daily_prices`** (normally empty). No seeds.
- **Configuration:** `Settings` (env `.env`, case-insensitive, extra ignore): `DATABASE_URL`, `REDIS_URL`, `ALLOWED_ORIGINS`, `ENVIRONMENT`, `CACHE_TTL_*`, `MARKET_DATA_*`, `MAX_SIMULATIONS`, `DEFAULT_*`, `JWT`? none. Secrets (`POSTGRES_PASSWORD`, `DATABASE_URL`, `REDIS_URL`, `ALPHA_VANTAGE_API_KEY`) read from env only; `app/config.py` source comments document a previously committed real-looking credential that has since been replaced in source with `CHANGE_ME`, but it remains in git history. `backend/alembic.ini` has a `sqlalchemy.url` with `postgres@db` placeholder; `env.py` overrides it. `backend/.env` on disk contains real-looking local credentials (gitignored).

## 4. Existing API routes and methods

Base: `/api/v1`. Case-converted camelCase responses. `PortfolioOut` timestamps ISO-8601; UUIDs as strings. Captured baseline OpenAPI at `docs/architecture` phase-0 scratch (not committed); list:

### Portfolio router (`/portfolios`)

| Method | Path | Request | Response | Notes |
|---|---|---|---|---|
| GET | `/api/v1/portfolios` | – | `PortfolioSummary[]` | ordered `created_at desc`; `value` not market value; `holding_count`; `holdingCount` after case conversion |
| POST | `/api/v1/portfolios` | `PortfolioCreate{name,description?,currency="USD",benchmark?}` | `PortfolioCreateResponse{id,name,description?,currency,benchmark?}` **201** | NOT `PortfolioOut`; no holdings; `value` not accepted |
| GET | `/api/v1/portfolios/{portfolio_id}` | path uuid | `PortfolioOut` | 404; enriched prices; `value`=cost basis snapshot; `market_value`,`pnl`,`return_pct`; holdings `current_price`,`market_value`,`weight`,`gain_loss`,`gain_loss_pct`,`avg_cost`,`asset_class`,`id`,`ticker`,`quantity` |
| PUT | `/api/v1/portfolios/{portfolio_id}` | `PortfolioIn{name,holdings[1..50]{ticker,quantity,avg_cost,asset_class="equity"},value}` | `PortfolioOut` | full replace of name/value + holdings; **does not update description/currency/benchmark**; 404; holding `ticker`≤10; quantity/avg_cost `float`>0 |
| PATCH | `/api/v1/portfolios/{portfolio_id}` | `PortfolioPatch{name?,description?,currency?,benchmark?}` | `PortfolioOut` | only `exclude_unset`; 404; does not touch holdings |
| DELETE | `/api/v1/portfolios/{portfolio_id}` | – | 204 | hard delete; holdings cascade; 404 |
| GET | `/api/v1/portfolios/{portfolio_id}/analytics` | – | `PortfolioAnalytics` | 404; `portfolio_id`,`market_value`,`cost_basis`,`pnl`,`return_pct`,`volatility`,`sharpe_ratio`,`var_95`,`holdings_count`; `cost_basis=portfolio.value`, not holdings cost; returns are pooled across assets, not weighted portfolio returns; reads empty `daily_prices`; known correctness issues |
| POST | `/api/v1/portfolios/{portfolio_id}/holdings` | `HoldingIn` | `PortfolioOut` | 404; appends; `ticker` upper-cased; no duplicate check; holding `id` server UUID; `weight=0` inserted |
| PATCH | `/api/v1/portfolios/{portfolio_id}/holdings/{holding_id}` | `HoldingPatch{quantity?>0,avg_cost?>0,asset_class?}` | `PortfolioOut` | 404 portfolio or holding; cannot edit ticker; `exclude_unset` |
| DELETE | `/api/v1/portfolios/{portfolio_id}/holdings/{holding_id}` | – | `PortfolioOut` | 404 portfolio; **holding-not-found also returns portfolio** (no check); response not 204 |

### Risk router (`/risk`)

| Method | Path | Request | Response |
|---|---|---|---|
| POST | `/api/v1/risk/metrics` | `RiskRequest{tickers[1..50],weights[1..50],portfolio_value=100000>0,confidence_level=0.95∈[0.90,1.0),time_horizon=1∈[1,252],lookback_days=252∈[30,1260],method="historical"|"parametric"|"monte_carlo"}` | `RiskMetrics{var{var_pct,var_dollar,confidence_level,time_horizon,method},cvar{cvar_pct,cvar_dollar,confidence_level,time_horizon},sharpe_ratio?,sortino_ratio?,max_drawdown?,annualized_return?,annualized_volatility?,beta?,correlation_matrix?,tickers}` |

- `422` if `len(tickers)!=len(weights)`; `422` `ValueError` (e.g. weights alignment failure, no prices); `500`. **Weights are not validated to sum to 1 or be non-negative**; service re-normalizes over returned tickers. `method=monte_carlo` returns historical numbers labeled `monte_carlo`. No portfolio id; no snapshot persistence; no request id; no org/tenant; no risk limits.

| Method | Path | Response |
|---|---|---|
| GET | `/api/v1/risk/methods` | `{"methods":[{"id","description"}...]}` = historical, parametric, monte_carlo |

### Simulation router (`/simulation`)

| Method | Path | Request | Response |
|---|---|---|---|
| POST | `/api/v1/simulation/run` | `SimulationRequest{tickers[1..50],weights[1..50],portfolio_value=100000>0,num_simulations=10000∈[100,100000],time_horizon=252∈[1,1260],lookback_days=252∈[30,1260],confidence_level=0.95∈[0.90,1.0),random_seed?}` | `SimulationResult{num_simulations,time_horizon,initial_value,final_values{p5,p10,p25,p50,p75,p90,p95},var_dollar,cvar_dollar,probability_of_loss,expected_final_value,paths_sample?[[float]]}` |

- `422` mismatched lengths; `422` `num_simulations > max_simulations`; `422` `ValueError`; `500`. `time_horizon` here = trading days; defaults differ from `SimulationRequest` page defaults. `random_seed` disables cache read/write; `sample_paths` uses separate seeded RNG. `paths_sample` subset 50, downsampled, rounded 2dp. Synchronous; no 202; no cancellation (request cancellation would cancel HTTP but NumPy compute in same event-loop thread! `run_simulation` runs synchronously inside async handler, **blocking the event loop**; num_simulations=100k × time_horizon=1260 × k would exhaust memory (`M × T × k` float array); no capacity guard).

| Method | Path | Response |
|---|---|---|
| GET | `/api/v1/simulation/defaults` | `num_simulations`,`max_simulations`,`time_horizon`,`confidence_level` (middleware→camelCase `numSimulations`,`maxSimulations`,`timeHorizon`,`confidenceLevel`); server `time_horizon=1` returned although `SimulationRequest.time_horizon` default=252 |

### Ops
| Method | Path | Response |
|---|---|---|
| GET | `/health` | `{"status":"ok","version"}`; `/health/live`,`/health/ready` **not implemented**; Redis/Postgres not checked |

## 5. Authentication and authorization status

- **No authentication anywhere.** No login/logout/refresh/register, no JWT issuance/verification, no API keys, no middleware reading `Authorization`, no user model, no `HTTPBearer`, no `OAuth2`. `RiskRequest`, `PortfolioCreate`, etc. accept no caller identity. `Organization`, `OrganizationMember`, `Role`, `Permission`, `User`, `RefreshToken`, `AuditLog` absent.
- **No authorization.** No policies, roles, permissions; no per-portfolio ownership checks; `GET /portfolios` returns *all* portfolios; any caller can read/modify/delete any portfolio id; `portfolio_id` in body/path is trusted; no `organization_id` at all; no tenant resolution; no RLS. No `CurrentUser`/`CurrentTenant`. No admin paths.
- **No audit logging.** Only request logs (method/path/status/duration) + app logs via structlog; no `audit_logs`; no actor; no before/after; no idempotency. No request correlation.
- **Frontend** contains a `localStorage.getItem("risklens_token")` bearer hook but nothing sets it; no token storage code. Next.js `rewrites` proxy would forward headers in frontend-proxied calls but `apiClient` calls backend directly.
- **Secure defaults gaps:** permissive CORS (`*` methods/headers + credentials; origins from config, not enforced production); no security headers on API; no rate limiting; no CSRF (no cookie auth); no secrets rotation; `.env` files on disk; hardcoded remote API base URL in committed frontend source; `market_data_fallback_enabled=true` in non-production; `database_url` placeholder committed; previously committed credential in git history; no `.env.example`.

## 6. Current data flow: frontend request → risk result

**Risk (`/risk/var`, dashboard, portfolio risk tab):**
1. `useRiskMetrics(portfolioId, positions)` builds `positions` from `portfolio.holdings[].marketValue`; filters positive; aggregates duplicate tickers; `weights = marketValue / totalValue`; `tickers`; `portfolio_value=totalValue`. `riskApi.getMetrics({tickers, weights, lookback_days:252, confidence_level:0.95, time_horizon:1, method:"historical", portfolio_value, ...})`. *Caller-selected `method`, `confidence`, `horizon` on the VaR page are not passed through in `useRiskMetrics`; it hardcodes 0.95/1/historical.*
2. `riskApi.getMetrics` *re-filters* positive weights, renormalizes, uppercases/trims tickers, sends `POST /api/v1/risk/metrics`.
3. `CaseConversionMiddleware` converts incoming keys. FastAPI `RiskRequest` validates; router checks equal lengths; `RiskService.compute_risk_metrics`.
4. `risk_key(...)` cache check (incomplete key). `MarketDataService.get_prices(tickers, lookback_days)`: per ticker `prices:{ticker}:{lookback_days}` cache → `_fetch_from_provider_or_raise` (yfinance) retries → synthetic fallback (non-production) → cache 300s. Tickers that fail are dropped. `pd.DataFrame(...).dropna(how="all")`. `log_returns`. `_align_weights`. Covariance. `historical_var` / `parametric_var`. `historical_cvar` / `parametric_cvar`. Aux metrics. Sanitize. Cache 60s. `RiskMetrics`.
5. Middleware camelCases keys. `apiClient` returns. `VarResultsPanel` renders `varDollar`, `varPct`, `cvarDollar`, `cvarPct`, `sharpeRatio`, `sortinoRatio`, `maxDrawdown`, `annualizedVolatility`, `annualizedReturn`, `correlationMatrix`, `tickers`, `confidenceLevel`, `timeHorizon`, `method`. `safeNumber`/fallbacks render `—` or 0.

**Simulation (`/simulation`):** `useSimulationPage` builds `positions` from market value weights; `simulationApi.run` `POST /simulation/run`; `SimulationService.run`; `run_simulation`; `simulation_summary`; response rendered. No persistence; cache keyed by tickers/weights/n_sims/horizon only when no seed.

**Portfolio risk numbers:** `PortfolioService._to_out` computes *portfolio* market value/cost/PnL from holdings vs `avg_cost`, *not* fed into `/risk/metrics`; `portfolio_value` for risk comes from frontend market value; `GET /portfolios/{id}/analytics` is separate and inconsistent; `Holding.currentPrice` comes from `MarketDataService.get_latest_prices` (5-day cache `prices:{t}:5`, last non-NaN).

**Stress:** `/risk/stress` purely client-side. **No Python risk-engine separation:** FastAPI itself runs all numerical code in-process; no gRPC; no worker; no queue; no tenant; no async job.

## 7. Existing tests and coverage gaps

### Backend (baseline `venv/Scripts/python -m pytest app/tests` run from `backend/`)

**`155 passed, 9 warnings in 24s`** on SQLite in-memory baseline (no `TEST_DATABASE_URL`); PostgreSQL Alembic path exists in conftest. No coverage measurement run. Structure:

- `tests/unit/analytics` — `test_returns`, `test_volatility`, `test_covariance`, `test_var` (+ CVaR), `test_monte_carlo`. Mixed property + example tests. **Gaps:** no explicit test that `annualized_return` receives *simple* returns; no test that `_max_drawdown` uses exponentiated log returns; no test that `_sortino` uses correct downside deviation; no golden numeric vectors pinned; no test for `monte_carlo` `RiskMethod`; no test `parametric_cvar` negative-case not `abs()`; no test historical VaR/CVaR clamping; no test weight ordering vs sorted tickers cache key; no test `num_simulations` memory caps; no test `log_returns` `dropna(how="any")` alignment behavior; `test_positive_values` only shows positive on benign inputs; no test GBM log-normality; no tests for `cagr`, `rolling_returns`, `var_from_simulations`, `cvar_from_simulations`, `parkinson`, `ledoit_wolf`, `ewma` correctness against reference; `cholesky_decompose` reconstruction `atol=1e-6` on *regularized* matrix, not exactly `cov`.
- `tests/unit/api` — portfolio/risk/simulation API shapes, 422s, mocked services. No auth tests. Stale/mock shapes in some tests.
- `tests/unit/services` — market data (incl. synthetic fallback tests presumably; retry; cache; NaN safety), portfolio service NaN/Inf safety, risk service, simulation service.
- `tests/integration/portfolio` — real session CRUD; patch/holding CRUD; NaN/Inf root causes; camelCase holdings test. `tests/integration/risk` — pipeline with `sample_prices`, mocked cache; risk shape; correlation diagonal. `sample_prices` *simple* random-walk prices.
- **Missing:** golden regression tests for all formulas (baseline vectors captured in Phase 0), financial correctness tests for issues in `financial-correctness-review.md`, tenant isolation, concurrency, idempotency, contract tests vs frontend, OpenAPI snapshot, fuzzing, performance, security scans.

### Frontend (baseline)

- `npm test` **cannot run**: `jest.config.ts` requires `ts-node` which is not installed; repo `testMatch` `<rootDir>/__tests__/**/*.(ts|tsx)`. With an equivalent temporary JS config (outside repo) + `.test.` matching: **41 failed / 25 passed / 66 total**; failures include stale tests referencing removed components (`Header`, `SidebarNav`, `Pagination`, `RiskBreakdownChart`, `RiskMetricsCard`, `PortfolioSummaryCard`, `Pagination`, `PaginationControls`, `PortfolioHoldingsTable`), stale hooks API (`startSimulation`, `getStatus`, `progress`, `clearError`, `isError`, `getById`, `SimulationResults`, `RiskBreakdownResponse`, `RiskCalculationParams`, `MonteCarloParams`, `benchmarkTicker`, `avgCost` on `Holding`, ...), stale shapes. `npm run type-check` **fails on `__tests__/**`**; app source itself has no type errors; `npm run build` **succeeds** (build skips test type checking); `npm run lint` **broken** — Next.js 16 removed `next lint`; `next lint` is invoked with `lint` as directory. No test coverage output.
- `frontend/__tests__` count 16 suites / 66 tests. `__mocks__` only `styleMock`. No e2e, no contract test against real backend, no MSW.

## 8. Existing Docker / Compose / CI configuration

**Backend Dockerfile** (multi-stage `base`→`deps`→`test`→`final`; python:3.12-slim; `gcc`,`libpq-dev`,`curl`; pip install requirements (+dev in test); `COPY app/`; non-root `appuser` uid/gid 1000; `EXPOSE 8000`; `HEALTHCHECK` curl `/health` `${PORT:-8000}`; `CMD sh -c exec uvicorn ... --port ${PORT:-8000}`; PORT; no `.env` inside image). Build not run in Phase 0.

**`backend/docker-compose.yml`:** `app` (build ., `sleep 5`, `alembic upgrade head`, `uvicorn --reload`, ports 8000, `DATABASE_URL`→`db`, `REDIS_URL`→`redis`, `env_file .env`, volume `.:/app`, depends `db`,`redis`); `db` postgres:15 `POSTGRES_USER=postgres POSTGRES_PASSWORD=postgres POSTGRES_DB=portfolio_risk`, env_file `.env`, ports 5432, volume `postgres_data`; `redis` redis:7 ports 6379; `postgres_data` volume. **Database password `postgres` committed** in compose. No RabbitMQ. No worker. No frontend. `backend/docker-compose.test.yml` separate test PG (postgres:16-alpine `test`/`test`/`testdb`, port 5433, volume) + app_test pytest.

**No `docker-compose.override`, no `.env.example`, no `.dockerignore` issues beyond backend `.dockerignore`. No `Dockerfile` for frontend; no repo-root compose. No `render.yaml`, `railway.*`, `vercel.json`, `Procfile`; `frontend/package.json` git history references Railway; `apiClient` references Render.** No Kubernetes.

**CI:** no `.github/workflows`, no `azure-pipelines`, no `gitlab-ci`, no Jenkinsfile, no Makefile, no pre-commit config committed despite `pre-commit` in dev requirements. No dependency scanning, no image scanning, no formatting gate. `ruff`/`mypy` in dev requirements but not run in baseline; **`venv/Scripts/python -m ruff check app tests` failed: `No module named ruff`.** Frontend eslint config presumably `eslint-config-next` but `next lint` removed; `npm run lint` failed `EXIT=1`.

## 9. Security-sensitive observations (evidence, not fixes)

1. `allow_origins=settings.allowed_origins`, `allow_credentials=true`, `allow_methods=["*"]`, `allow_headers=["*"]`; production safety depends on env; no secure check.
2. No `ENVIRONMENT=production` guards for CORS/Swagger beyond docs disable; `/openapi.json` still served in production.
3. No request body size limits; `num_simulations` up to 100k × horizon 1260 × k memory explosion (`M,T,k` `float64`); event-loop blocking; no `RESOURCE_EXHAUSTED`; no timeouts on Python compute; `MarketDataService` per-ticker retries amplify load; `yfinance` untrusted network data; prices are not validated `>0`, `finite` before `log_returns` (it drops inf/NaN but invalid prices get dropped, which silently changes weights); no provenance flag for synthetic fallback.
4. Cache poisoning/staleness: incomplete keys; `cache_get` returns attacker-controlled JSON if Redis shared; `json.dumps` of numpy scrubbed; `sanitize_numeric` hides NaN instead of erroring; `hash()` randomization in synthetic fallback.
5. `stable_hash` uses MD5 (not security-critical but noted); `localStorage` token read; hardcoded remote API; `X-Request-ID` untrusted client value would need sanitization if propagated.
6. No secrets in repo output; `backend/.env`, `frontend/.env.local`, `backend/venv` gitignored but present on disk; `backend/.env` contains real-looking local PostgreSQL credentials; **git history contains a previously committed real-looking PostgreSQL credential** (documented in `app/config.py`); `docker-compose.yml` commits `postgres/postgres`.
7. `PortfolioService` trusts caller-provided `asset_class`, `currency`, `benchmark`, `description`; no length checks server-side on `description`; `currency` no ISO validation; `benchmark` no instrument check.
8. Error responses from `/risk/metrics` router `500` include `str(exc)`! `raise HTTPException(status_code=500, detail=f"Risk computation failed: {exc}")`. **Internal error details are exposed to callers** (currently FastAPI returns `detail`; middleware case-converts keys but not values). Similarly `/simulation/run` `detail=f"Simulation failed: {exc}"`. The global unhandled handler hides unexpected errors, but router-mapped `Exception` leaks messages. Finding.

## 10. Deployment model (current)

- Local dev: `backend/docker-compose.yml`; or `uvicorn app.main:app` + external PostgreSQL + Redis; `alembic upgrade head`; `.env`. Frontend `npm run dev`; `NEXT_PUBLIC_API_BASE_URL`/`NEXT_PUBLIC_API_URL`. 
- Production-ish: backend `Dockerfile` runnable on any container host; healthcheck `/health`; `PORT`. Frontend Next.js `npm run build` + `npm start`. Hosted instances referenced in committed frontend: Render backend URL `portfolio-risk-analytics-platform.onrender.com`, Railway hints in git history. Git history shows Railway Dockerfile fixes (repo no longer has it). Frontend repo has no platform config. PostgreSQL + Redis externally provided. No migration orchestration in image; compose runs alembic. No blue/green, no canary, no staging, no secrets manager, no backups documented, no observability, no RBAC. `ENVIRONMENT=production` disables docs + forces `market_data_fallback_enabled=false`.
- Selected .NET version for target (Phase 2+): **.NET 8 LTS** if available, else .NET LTS installed; environment has .NET SDKs 8.0.417 & 11.0.100, runtimes 8/10/11; internet available for NuGet. Final version recorded in `migration-plan.md`. No .NET code exists yet (Phase 0 per instructions).
