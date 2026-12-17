# Redis Inventory

**Client:** `backend/app/cache/redis_client.py`; `redis.asyncio` (redis-py 5.0.4, `hiredis`), `from_url(settings.redis_url, encoding="utf-8", decode_responses=True)`; singleton `_redis`; `close_redis`. `REDIS_URL` (default `redis://redis:6379/0`; local `.env` may point elsewhere; compose `redis://redis:6379/0`). **No Redis `db`/TLS/auth/TLS-CA/username/password options**; `REDIS_URL` can embed them. No connection pool sizing, no `socket_timeout`, no `health_check_interval`, no retry policy, no cluster/sentinel. **FastAPI lifespan calls `get_redis()` but never `PING`; logs "Redis connected" unconditionally.** `get_redis` is called lazily; `cache_get`/`cache_set` swallow all exceptions and return `None`/no-op; readiness not verified. **No tenant scoping anywhere.** **No versioned namespace**; key prefixes are ad-hoc. **`CACHE_TTL_*` explicit TTLs; `cache_set` requires `ttl`.** No stale fallback, no negative caching, no stampede mitigation, no per-key locks, no `XFETCH`, no metrics (hits/misses/errors/invalidations/stale). `structlog` warnings log `key`/`pattern` + error (no value); keys contain only instrument/portfolio-ish data, no secrets; but raw keys would leak if sensitive content were ever keyed. `json.dumps`/`json.loads`; `sanitize_numeric` ensures no NaN/Inf in outputs; **no serialization version marker in payload**; no compression. No Lua scripts. No Redis streams/pubsub. **Redis is used only for cache; RabbitMQ is not present.** 

Audit source: `backend/app/cache/*`, `backend/app/services/market_data_service.py`, `backend/app/services/risk_service.py`, `backend/app/services/simulation_service.py`, `backend/app/config.py`, `backend/docker-compose*.yml`, `backend/Dockerfile`, `backend/app/tests/*`, `backend/.env` key names. Baseline verified Redis 7 container + reads/writes working for `prices`/`risk`/`sim` namespaces.

---

## 1. Key inventory

### K1. Market price cache — `price_key(ticker, lookback_days)`
- **Pattern:** `prices:{ticker}:{lookback_days}`
- **Constructed by:** `MarketDataService._get_ticker_prices`. `ticker` passed through un-normalized by `get_prices` callers; `HoldingIn` uppercases holding tickers; `RiskRequest` tickers are **not** server-normalized; frontend uppercases. `lookback_days` int. No tenant/org; no as-of; no source (`yfinance` vs synthetic!); no adjusted vs raw flag; no provider; no serialization version; no market-data revision.
- **Value (JSON object):** `{"prices": {"YYYY-MM-DD": <float close>, ...}}`. Prices are `series.items()` keyed by `str(k.date())`, value `v` (float, `dropna()`; NaN would serialize `NaN` invalid JSON! `json.dumps` default allows NaN; `json.loads` would read it back; but `series.dropna()` removes NaN; synthetic/provider positive checks are NOT applied. `close.dropna()`. Non-positive prices are not filtered; `log_returns` would drop resulting inf/NaN rows downstream but would *silently remove observations*.). `_get_ticker_prices` writes only on provider/synthetic success; on cache hit rebuilds `pd.Series(cached["prices"], name=ticker)`, `index=pd.to_datetime(index)`. **Synthetic fallback results are cached exactly like real provider results** for `cache_ttl_prices`. `cache_get` failures → treated as miss.
- **TTL:** `settings.cache_ttl_prices` = **300 s** (5 min); explicit `SETEX`. 
- **Readers:** `_get_ticker_prices`; `get_prices` per ticker; `get_latest_prices` uses key `prices:{ticker}:5`. 
- **Invalidation:** none; `cache_delete`, `cache_delete_pattern` available but **unused**; no invalidation on market-data change (none managed); no invalidation on portfolio/holding change (not keyed by portfolio); expiry only. 
- **Risks:** stale adjusted-close prices; synthetic cached; synthetic `abs(hash(ticker))` randomization **across processes**; per-`lookback_days` fragmentation; duplicate keys per lookback; key not tenant-scoped; key case sensitivity; `KEYS` scan in `cache_delete_pattern`; unbounded key count per ticker×lookback (bounded TTL but high churn; no `maxmemory-policy` guidance); provider errors cached synthetic; no `source` field; date keys are exchange-local `k.date()`; no instrument id. 

### K2. Risk-result cache — `risk_key(...)`
- **Pattern:** `risk:{tickers_sorted_csv}:{weights_csv}:{method}:{confidence}:{horizon}`
- **Details:** `tickers` `",".join(sorted(tickers))`; `weights` `",".join(f"{x:.4f}")` in **original request order**; `method` = `RiskMethod.value` (`historical|parametric|monte_carlo`); `confidence` `str(float)`; `horizon` int. 
- **Value (JSON object):** `RiskMetrics.model_dump()` (snake_case! middleware case-converts responses but cache stores raw `model_dump`; reads `RiskMetrics(**cached)`. Contains `var`,`cvar`,`sharpe_ratio`,`sortino_ratio`,`max_drawdown`,`annualized_return`,`annualized_volatility`,`beta`,`correlation_matrix`,`tickers`. `tickers` = tickers that returned data; `weights` actually used are re-normalized server-side but **not in key**; optional fields `None`. Sanitized. `correlation_matrix` `n×n`. `var.confidence_level`, `var.time_horizon`, `var.method`. No `organization_id`, no `portfolio_id`, no user, no `calculation_version`, no `engine_version`, no `input_snapshot`, no `request_id`, no `created_at`, no `serialization_version`, no `lookback_days`, no `portfolio_value`, no `currency`. 
- **TTL:** `settings.cache_ttl_metrics` = **60 s**. `SETEX`.
- **Read:** `RiskService.compute_risk_metrics` first. Cached response returned as-is. 
- **Write:** on successful computation. **Failures are not cached.** 
- **Invalidation:** none; no `cache_delete*`; no portfolio/holding invalidation. 
- **Known key-correctness defects (verified):**
  1. `portfolio_value` omitted → cached `var_dollar`,`cvar_dollar`,`var_pct`... `var_pct` itself doesn't depend on value but `var_dollar` does; **a request with `portfolio_value=999999` returns `varDollar` computed for `portfolio_value=100000`.** Confirmed live.
  2. `lookback_days` omitted → different market windows return cached results. Confirmed key construction; `_get_ticker_prices` per lookback cache doesn't help risk key.
  3. `tickers` sorted but `weights` not realigned → **`risk_key(["AAPL","MSFT"],[0.6,0.4])` vs `["MSFT","AAPL"],[0.4,0.6]` collide; `["MSFT","AAPL"],[0.6,0.4]` (wrongly aligned) collides with `["AAPL","MSFT"],[0.6,0.4]`.** Also duplicate tickers; case sensitivity; `.4f` rounding collisions; negative weights; weights summing differences within 1e-4 invisible. 
  4. `monte_carlo` cached separately but results are historical; `method` key doesn't distinguish real vs fallback historical. 
  5. Key `confidence` uses full `str()`, while price key uses `lookback_days`; `confidence` rounding absent; `horizon`. 
- **Risks:** stale risk results up to 60 s; incorrect results (see defects); **silently serving historical result for monte_carlo**; cross-request contamination because no `organization_id`/`portfolio_id` (two portfolios with same tickers/weights/params share results); `KEYS`; no stampede mitigation for expensive `100k` simulations; no cache version bump on formula change; cache read/write errors silently downgrade to recompute; no metrics. 

### K3. Simulation-result cache — `simulation_key(...)`
- **Pattern:** `sim:{tickers_sorted_csv}:{weights_csv}:{num_simulations}:{horizon}` 
- **Value (JSON):** `SimulationResult.model_dump()` snake_case; read `SimulationResult(**cached)`. Fields `num_simulations`,`time_horizon`,`initial_value`,`final_values`,`var_dollar`,`cvar_dollar`,`probability_of_loss`,`expected_final_value`,`paths_sample`. No `organization_id`, `portfolio_value`, `confidence_level`, `lookback_days`, `random_seed`, `calculation_version`, `engine_version`, `request_id`, `created_at`, `serialization_version`, `num_paths`. `paths_sample` rounded; `num_simulations`. 
- **TTL:** `settings.cache_ttl_simulation` = **600 s**. Only **read + written when `req.random_seed is None`.** With `random_seed`, **neither cache read nor write**; `sample_paths` chart sampling uses separate `np.random.default_rng(req.random_seed)`. 
- **Key construction omissions (verified live):** `portfolio_value` omitted (returns `var_dollar` computed for prior `portfolio_value`, `initial_value`, etc.); `confidence_level` omitted (returns `var_dollar`,`cvar_dollar` for prior confidence); `lookback_days` omitted; `num_simulations` + `horizon` + sorted `tickers` + `weights.4f` only. `num_simulations` keyed; `time_horizon` keyed as `horizon`. **Cache key cannot distinguish `random_seed` but random_seed requests bypass cache.** 
- **Invalidation:** none. 
- **Risks:** incorrect reuse across `portfolio_value`,`confidence_level`,`lookback_days`; cross-tenant sharing; stale risk results; `sample_paths` `paths_sample` returned from cache not matching requested chart; no stampede protection for expensive runs; no convergence diagnostic; `KEYS`. 

### K4. Key builders that are **not** used / not matching suggested targets
- No `portfolio:v1:{organizationId}:{portfolioId}` key. No `portfolio-risk:v1:{organizationId}:{portfolioId}:{calculationHash}` key. No `risk-limit`, `market-data:v1`, `session`, `refresh-token`, `outbox`, `idempotency`, `rate-limit`, `lock`, `recommendation`, `audit` keys. `PortfolioService` portfolio reads always hit PostgreSQL; holdings always hit PostgreSQL. `stable_hash` helper exists but `risk_key` doesn't use it. 
- `cache_delete`, `cache_delete_pattern`, `price_key`, `risk_key`, `simulation_key` re-exported in `app.cache`. `cache_delete_pattern` uses `KEYS`, not `SCAN`. 

---

## 2. TTLs

| Keyspace | TTL (s) | Setting | Notes |
|---|---|---|---|
| `prices:*` | 300 | `CACHE_TTL_PRICES` (`cache_ttl_prices`) | Per `(ticker,lookback_days)`. |
| `risk:*` | 60 | `CACHE_TTL_METRICS` (`cache_ttl_metrics`) | Per incomplete key. |
| `sim:*` | 600 | `CACHE_TTL_SIMULATION` (`cache_ttl_simulation`) | Only unseeded. |
| `prices:{t}:5` | 300 | `cache_ttl_prices` | `get_latest_prices`. |
| Refresh tokens | — | none | No refresh tokens. |
| Idempotency | — | none | No idempotency keys. |

**No explicit TTL = none; all `cache_set` calls pass TTL.** No `PERSIST`. No jitter. No `maxmemory` / eviction policy in repo; compose uses stock `redis:7`. No key cardinality monitoring. No `EXPIREAT`. `prices` keys persist up to TTL but contents include up to `lookback_days` points; `.iloc[-lookback_days:]`. 

## 3. Serialization

- `json.dumps(value)`, `json.loads(raw)`. JSON only; no pickle. `sanitize_numeric` removes NaN/Inf from risk/simulation; `_to_out` scrubs portfolio; **`_get_ticker_prices` relies on `dropna`, not `math.isfinite`**; `json.dumps` would emit `NaN`/`Infinity` which Python `json.loads` would read but downstream `log_returns` would drop. No schema validation on cache read; `RiskMetrics(**cached)` / `SimulationResult(**cached)` would raise on malformed cache → `cache_get` swallows `JSONDecodeError` returns `None`, but `RiskMetrics(**cached)` validation error would propagate **after** `cache_get` returns bad JSON... `cache_get` only swallows errors around `json.loads`; it returns `None` on `json.loads` failure; if `json.loads` succeeds but shape is wrong, `RiskMetrics(**cached)` raises. `sanitize_numeric`. No versioning; old serialized shapes would break. `cache_set` on `json.dumps` failure swallowed. 
- Price payload `{"prices": {date: float}}`; `pd.Series(...); pd.to_datetime`. Timestamps `k.date()`. 

## 4. Cache invalidation behavior (current = none)

- Portfolio create / patch / PUT / holding add / patch / remove / delete: **no cache invalidation calls** in `PortfolioService`, `PortfolioRepository`. Risk cache is keyed by tickers/weights, not portfolio id; portfolio composition changes don't invalidate `risk:*`/`sim:*`; a client re-request with changed tickers/weights would compute fresh anyway, but a request with *same* tickers/weights after holdings changed returns cached. `value`,`market_value`,`pnl` aren't cached. 
- Market-data changes: no invalidation; `prices:*` expires 300 s; no `cache_delete_pattern("prices:*")`; no `market-data` invalidation on `daily_prices` writes (none); no `adj_close` revision check. 
- Risk-limit changes: no risk limits. Recommendations: none. 
- Logout/user change: no keys. 
- Cache failure: `cache_get` returns `None` (recompute); `cache_set` no-op. No `stale fallback`; no `stale-while-revalidate`. 

## 5. Target mapping (Phase 3+, no key renames without migration)

- Replace `prices:` → `market-data:v1:{source}:{instrumentId}:{asOfDate}` or versioned `prices:v1:{ticker}:{lookback}:{asOf}:{source}`; retain read-through of existing keys if needed. 
- Replace `risk_key` with `portfolio-risk:v1:{organizationId}:{portfolioId}:{calculationHash}` where `calculationHash` = stable hash (SHA-256, not MD5) of normalized tickers+weights+params+**`portfolio_value`,`lookback_days`,`confidence_level`,`time_horizon`,`method`,`currency`,`input_snapshot_version`,`calculation_version`,`engine_version`**. 
- `portfolio:v1:{organizationId}:{portfolioId}` cache-aside for reads; invalidate after portfolio/holding changes; `risk-limit:v1:{organizationId}:{portfolioId}`. 
- **Payload wrapper:** `{serializationVersion, createdAt, organizationId, ..., data}`. 
- **Stampede mitigation:** per-key `SET NX PX lock`, `singleflight`, or `XFETCH`; only for expensive `simulation`/`risk`. 
- **Metrics:** `cache_hits`,`cache_misses`,`cache_errors`,`cache_invalidations`,`cache_stale_fallback`,`cache_stampede_lock_wait`. 
- **Tenant scoping:** `organizationId` from verified claims, never request payload; org-derived key prefix; no shared un-scoped results. 
- **Do not cache synthetic market data**; tag `source=synthetic`, disable in production (already `market_data_fallback_enabled` forced false when `ENVIRONMENT=production`, but dev caches synthetic). 
- Scan (`SCAN`) instead of `KEYS`. `maxmemory-policy`, durability expectations: **Redis is cache, not source of truth; no refresh tokens/secrets; data loss acceptable but cold-start recompute; no exactly-once.** 
