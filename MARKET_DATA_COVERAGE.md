# Market Data Coverage (M8 + Phase 1 live-market)

## Phase 1: Provider abstraction + historical OHLCV (`feature/live-market-phase1`)

New internal Python service `services/market-data-service/` (FastAPI, uvicorn on `127.0.0.1:8001`)
exposes a `ProviderAdapter` protocol (`get_history(symbol, interval, start, end) -> [Candle]`,
`get_quote(symbol) -> Quote`), UTC-normalized `Candle = {t, o, h, l, c, v}`, symbol/timestamp
normalization, and canonical interval mapping: `1m, 5m, 15m, 30m, 1h, 4h, 1d, 1w`.
Unsupported intervals/providers fail explicitly (no silent substitution, no fabricated series).

| Adapter | Source tag | Quote | History intervals | Licensing / status |
|---|---|---|---|---|
| `finnhub.py` | `finnhub` | `/quote` + `/search` **VERIFIED live (2026-12-30, free tier, delayed)** | `1m,5m,15m,30m,1h,1d,1w` — `/stock/candle` **403 premium** on free plan; mapped to `PremiumRequired` | Paid plan required for candles (`FINNHUB_CANDLES_ENABLED=true` only with paid plan); free quotes explicitly `delayed=true` |
| `twelvedata.py` | `twelvedata` | `/quote` implemented | All 8 canonical intervals (`1min..1week`) | Env-only key; free tier quota/rate-limited; review terms before paid redistribution. **VERIFIED live** (2026-12-30): `1d/1y` 251 candles (`2025-12-29T00:00:00Z..2026-12-28T00:00:00Z`), `1h/1w` 25 candles (`2026-12-22T14:30:00Z`), `delayed=true`, quality clean |
| `yahoo.py` | `yahoo-research` | `unavailable` (`research_only_no_quote`) | Research/backfill ONLY (`1m,5m,15m,30m,1h,1d,1w`) | **Unofficial interface — NOT licensed for paid redistribution.** Backfill/research only; never a live quote or streaming source |

ASP.NET proxy (`src/PortfolioRisk.Api/Controllers/LiveMarketController.cs`, `api/market`
version-neutral, `[Authorize]` + authenticated `ICurrentUser.OrganizationId` propagated as
`X-Organization-Id` header to the internal service; bearer tokens and provider keys never forwarded):

- `GET /api/market/symbols?q=` — Finnhub `/search`
- `GET /api/market/quote/{symbol}` — Finnhub `/quote` (delayed)
- `GET /api/market/history/{symbol}?interval=1d&range=1y` (`range` in `1d,1w,1m,3m,6m,1y,5y`
  or explicit `start`/`end`; optional `provider=` disables fallback)
- `GET /api/market/providers` — health + supported intervals per provider (`streaming=false`)

**Quality gate (historical OHLCV):** mirrors the existing EOD `CandleSeriesQuality.Evaluate`
thresholds (`>=20` bars, duplicate timestamp ratio `<=5%`, positive closes, zero-return ratio
`<=80%`, return std `>=1e-5`), with a timestamp-preserving overload for intraday bars so multiple
bars on the same UTC date are not collapsed. Degraded/insufficient series return `422
status=insufficient_data` with `candles=[]` (or `503 premium_required/rate_limited/unavailable`);
never `Ok` with a flat/degraded series. Live proof (2026-12-30): `provider=finnhub` on 1d returned
`503 premium_required` with 0 candles; a duplicate-heavy intraday TwelveData response was rejected
with `422 insufficient_data` (0 candles), while clean daily/intraday series returned `200 ok`.

## Phase 2: single-connection upstream ingest + Redis pub/sub fan-out (`feature/live-market-phase2`)

No candle aggregation yet. No frontend changes. Finnhub free-tier WS is treated as
**delayed** (`delayed_flag=true` on every tick) and is never labeled live.

**Upstream connection manager** (`services/market-data-service/app/streaming/`):
- One persistent WebSocket connection **per provider** (Finnhub: single
  `wss://ws.finnhub.io?token=...`). No per-user/per-request sockets.
- Ref-counted subscribe/unsubscribe: subscribe on first watcher, unsubscribe on last.
- Reconnect with exponential backoff + jitter; on reconnect re-subscribes all
  currently-watched symbols.
- Gap honesty: disconnect/reconnect windows are logged (`gap_logged=true`,
  `fabricated_ticks=false`); **no synthetic ticks are backfilled** for gaps.
- Provider health state: `connected | reconnecting | down` + `lastTickTs` /
  reconnect/error metadata, surfaced via `GET /stream/status` and `/health`.

**Normalized tick contract** (every tick carries source + delayed flag):
```json
{
  "symbol": "AAPL",
  "provider": "finnhub",
  "price": 343.63,
  "volume": 10.0,
  "ts_utc_ms": 1700000000000,
  "source": "finnhub",
  "delayed_flag": true
}
```

**Redis pub/sub channel contract** (Redis pub/sub chosen; no replay/Streams in Phase 2):
- Per-symbol: `market:tick:{SYMBOL}` (e.g. `market:tick:AAPL`)
- Fan-out:    `market:tick:all` (every normalized tick)

**One-connection fan-out (diagram):**
```text
 [watcher A] --sub AAPL--                          +--> SubscriptionRegistry (refcount AAPL=2)
 [watcher B] --sub AAPL--/              |
                                        | first watcher => 1 upstream subscribe
                                        v
                         FinnhubStreamManager (ONE ws / provider)
                         wss://ws.finnhub.io?token=***
                                        |
                                        | normalized Tick (source+delayed_flag)
                                        v
                               Redis pub/sub publisher
                                 /                                 market:tick:AAPL                   market:tick:all
                 (per-symbol)                       (fan-out)

Last watcher unsubscribes => 1 upstream unsubscribe; connection may idle-close.
Disconnect => gap logged, no fabricated ticks; reconnect => resubscribe active symbols.
```

**Internal subscription control (called by API on behalf of users):**
- `POST /subscriptions` body `{"symbols":["AAPL"],"provider":"finnhub"}` (deduped, refcounted)
- `DELETE /subscriptions` body `{"symbols":["AAPL"],"provider":"finnhub"}`
- `GET /stream/status` (health + active subscription refcounts + channel contract)

**Redis wiring:** `docker-compose.phase2.yml` provides `redis:7` with `redis-cli ping`
health check; service uses `REDIS_URL` (e.g. `redis://redis:6379/0`). If unset, the
service runs with a null publisher (no fake ticks published). Smoke subscriber:
`services/market-data-service/scripts/redis_tick_smoke.py`.

**Proven by tests (mocked socket recorder, no real network/Redis):** two watchers same
symbol => exactly one upstream subscribe; last watcher => upstream unsubscribe + idle
close; reconnect restores active subscriptions; gap is logged and no synthetic ticks are
published; ticks publish to `market:tick:{SYMBOL}` and `market:tick:all` with
`source` + `delayed_flag=true`.

## Phase 3: OHLCV candle aggregation + reconnect reconciliation (`feature/live-market-phase3`)

No frontend changes. No risk/EOD path changes.

**Candle builder** (`services/market-data-service/app/candles/builder.py`): hardened,
lock-guarded, keyed by `(symbol, interval)`. Intervals: `1m,5m,15m,30m,1h,4h,1d,1w`
(bucket = `ts_utc_ms // interval_ms * interval_ms`). Directional rollover only
(`bucket > current` closes the current bar and opens a new one); late/older-bucket
ticks are dropped (open bar unaffected). Trade-id dedupe (stable key from
source+symbol+ts+price+volume) prevents double-counting; volume is accumulated
from tick volume.

**Events / Redis channel contract** (every event carries `source` + `delayedFlag`):
- `candle_update` (open bar, every accepted tick): `market:candle:live:{SYMBOL}:{INTERVAL}`
- `candle_close` (finalized bar, on bucket rollover only): `market:candle:{SYMBOL}:{INTERVAL}`

Payload shape:
```json
{
  "type": "candle_close",
  "channel": "market:candle:AAPL:1m",
  "candle": {
    "symbol":"AAPL","interval":"1m","t":"2026-12-30T14:01:00Z","bucketStartMs":...,
    "o":...,"h":...,"l":...,"c":...,"v":...,"tradeCount":...,
    "source":"finnhub","delayedFlag":true,"isClosed":true
  }
}
```

**Gap detection + reconciliation (critical):** expected next bucket is tracked per
`(symbol, interval)`. If a tick arrives beyond `expected+1`, the builder closes the
previous real bar but does **not** open a bar across the gap. The service fetches the
missing window from the Phase 1 history endpoint (`ProviderRegistry.get_history`) for
the same symbol/interval, records reconciled buckets as closed, then retries the
triggering tick. On reconnect, a recent-window reconciliation runs for active symbols.

**Honesty rules:** no candle ever spans a data gap; no carried-forward close is emitted.
If reconciliation fails or returns missing buckets, the window is marked **degraded**
(quality-gate vocabulary: `reconciliation_*` reason) and the triggering tick is
dropped rather than fabricated. Delayed feeds remain `delayedFlag=true` and are never
labeled live.

**Roll-up:** closed `1m` bars produce `5m/15m/30m/1h` candles (`rollup.py`). Higher
timeframes emit a close only when all constituent 1m buckets are present; an
incomplete (gapped) window is not emitted.

**Gap-reconciliation flow:**
```text
tick arrives (bucket > expected+1)
  -> close previous real bar (emit candle_close)
  -> DO NOT open new bucket
  -> fetch missing window via Phase 1 /history (same provider/interval)
       -> ok, all buckets present: mark closed buckets, retry tick, resume
       -> fail/missing: mark window degraded (no carried close), drop tick
reconnect -> resubscribe active symbols -> reconcile recent window per active symbol/interval
```

**Phase 4+ caveat (still applies):** Finnhub one-connection limit per API key; before any
realtime redistribution confirm plan/licensing (free tier is delayed/restricted).

## Phase 4: SignalR hub relay + live market terminal (`feature/live-market-phase4`)

No risk/EOD changes; no market-data computation in the browser. The frontend renders
Phase 1 history and relays Phase 2/3 Redis events; it never fabricates candles.

**Hub contract** — `MarketHub : Hub` at `/hubs/market`, `[Authorize]` (existing JWT
`risklens_token` via `Authorization: Bearer`), tenant-scoped via `ICurrentUser`
(`organization_id` claim), connection limit per user (`MarketHub:MaxConnectionsPerUser`,
default 4; excess connections rejected with `connection_limit_exceeded`).

Client -> server methods:
- `Subscribe(symbol, interval)` -> joins SignalR group `"{SYMBOL}:{INTERVAL}"`, calls
  Python `POST /subscriptions` (`{"symbols":[SYMBOL],"provider":"finnhub"}`) on behalf
  of the user with `X-Organization-Id` (never forwards bearer/provider keys). Returns
  `{ group, symbol, interval, subscribed, delayed: true }`.
- `Unsubscribe(symbol, interval)` -> leaves group, calls Python `DELETE /subscriptions`.
  Disconnect releases all active symbols for that connection. N browsers watching AAPL
  => Python refcount N => **1 upstream subscription** (Phase 2).

Server -> client relay (via `MarketRedisRelay` -> `IMarketEventSink` -> `IHubContext<MarketHub>`):
| Redis channel | SignalR method | Target group | Payload |
|---|---|---|---|
| `market:candle:live:{SYMBOL}:{INTERVAL}` | `candleUpdate` | `{SYMBOL}:{INTERVAL}` | Phase 3 `candle_update` JSON verbatim |
| `market:candle:{SYMBOL}:{INTERVAL}` | `candleClose` | `{SYMBOL}:{INTERVAL}` | Phase 3 `candle_close` JSON verbatim |
| `market:tick:{SYMBOL}` | `tick` | `{SYMBOL}:tick` | Phase 2 normalized tick JSON verbatim |

Event payload (forwarded verbatim; `source` + `delayedFlag` are never relabeled):
```json
{
  "type": "candle_close",
  "channel": "market:candle:AAPL:1m",
  "candle": {
    "symbol": "AAPL", "interval": "1m", "t": "2026-12-30T14:01:00Z",
    "o": 100, "h": 101, "l": 99, "c": 100.5, "v": 120,
    "source": "finnhub", "delayedFlag": true, "isClosed": true
  }
}
```
Tick payload uses Phase 2 snake_case fields (`source`, `delayed_flag`); both spellings
are preserved verbatim by the relay and interpreted honestly by the terminal.

**Relay honesty:** `MarketRedisRelay` reads `MarketHub:RedisUrl` or `REDIS_URL`. If unset
or unreachable, it logs a warning and emits **no events** (no synthetic candles/quotes).
On `POST /subscriptions` failure the hub sends `"streamStatus"` with `status="down"`,
`reason="upstream_subscription_failed"`, `delayed=true`.

**Frontend terminal** (`pages/markets.tsx`, `components/charts/`):
- `CandleChart.tsx` + `lightweightChartRenderer.ts`: lightweight-charts candlestick +
  volume histogram, crosshair/zoom, timeframe selector (`1m,5m,15m,30m,1h,4h,1d,1w`).
  On mount loads `GET /api/market/history/{symbol}?interval=&range=` (Phase 1 quality
  gate) then subscribes via SignalR for `candleUpdate` / `candleClose`.
- Visible badge: `Connecting / Delayed / Reconnecting / Down / Live`, derived from hub
  connection state + `delayedFlag` (delayed feeds never show "Live").
- Gap / insufficient history renders `"insufficient data for this window"`; no
  fabricated line or carried-forward close is ever drawn.
- `WatchlistPanel.tsx`: symbol search (`GET /api/market/symbols?q=`), per-user
  persisted watchlist (`localStorage` keyed by user id), latest quote + % change
  (`GET /api/market/quote/{symbol}`), realtime `tick` updates, and a market
  open/closed status line derived from the America/New_York exchange clock (not fabricated).

## Current status (launch)

| Data | Provider | Status | Notes |
|---|---|---|---|
| Historical prices / returns (candles) | Pluggable (`Data:History:Provider`, default `yfinance`) | **Beta fallback (active)** | `/risk/advanced` loads via `ICandleProvider` router; actual source recorded in response. Finnhub FREE plan does NOT provide `/stock/candle` (403 premium). Twelve Data supported as config swap. |
| Live/delayed quotes | Finnhub | **VERIFIED (quote, free tier)** | `/quote` returned HTTP 200 with numeric price (2026-12-23). Candle history remains yfinance beta (Finnhub candles are premium/403 on free plan). |
| News headlines | Configurable (`News:ApiKey`, default provider `finnhub`) | **Not configured by default** | If key unset, `GetRecentNews` returns `status=unavailable`, reason `news feed not configured`. No fabricated headlines/dates. |
| Company fundamentals | None | **Not connected** | `GetCompanyFundamentals` returns `status=unavailable`, reason `Fundamentals feed not connected`. |

## Historical candle providers (pluggable, config swap)

Configured via `Data:History:Provider` (default `yfinance`). Router falls back down configured order; every result/response carries the **actual source used** and `delayedFlag`.

| Provider | Free tier | Candles/history | Status in this project |
|---|---|---|---|
| `yfinance` | Free (unofficial) | Yes (beta/EOD) | **Default active fallback** (beta, no SLA) |
| `twelvedata` | Free tier (API key, quota-limited) | Yes (daily time_series) | **VERIFIED live (2026-12-23, AAPL)** via `/api/v1/risk/advanced` with `Data__History__Provider=twelvedata` (env-only key): `source=twelvedata`, `delayedFlag=true`, `var_historical_95=0.021100869386680984`, `dataSource=twelvedata`. Isolated key test: HTTP 200, `status=ok`, 10 values (first 2026-12-22 OHLCV). Fallback proof: bad key -> router fell to `yfinance` (source=yfinance, no crash). Free tier is rate/credit-limited; review terms before paid redistribution. |
| Alpha Vantage | Free (strict quota) | Yes (limited) | Option noted; not wired in this change |
| `finnhub` | Free plan: **candles PREMIUM (403)** | **NOT viable on free plan** | Quotes/news only on free plan. Candles require paid plan + `Finnhub:CandlesEnabled=true` |

## Finnhub plan reality (free tier)

- **Quotes (`/quote`)**: available on free tier (verify with real key).
- **Company news (`/company-news`)**: available on free tier (subject to limits).
- **Candle history (`/stock/candle`)**: **PREMIUM (403) on free tier — NOT viable for history on free plan.**
- **Rate limit (free)**: 60 calls/minute.

## Finnhub verification

- `FINNHUB_API_KEY`: provided via env (not committed). Verified with literal token (2026-12-23).
- Quote check (AAPL, literal token): `HTTP_STATUS:200`, body `{"c": 341.54, "d": -0.47, "dp": -0.1374, "h": 345.62, "l": 340.72, "o": 345.025, "pc": 342.01, "t": 1797973200}`.
- Candle check (AAPL, D, 2024-06-01..2024-06-15, literal token): `HTTP_STATUS:403`, body `{"error": "You don't have access to this resource."}` — **expected on Finnhub free plan (premium endpoint)**, not a code defect.
- Result: **Quotes VERIFIED (free tier, valid key). Candle history NOT AVAILABLE on free tier (403 premium)**; history remains on yfinance beta fallback until a licensed/paid candle feed is configured.

### To verify Finnhub (when key is regenerated)
1. Regenerate key at finnhub.io; set `FINNHUB_API_KEY` (env only; never commit).
2. Verify quote: `GET /quote?symbol=AAPL&token=<KEY>` -> expect HTTP 200 with numeric `c` price. Record raw status/body.
3. Candle (free plan expectation): `GET /stock/candle?symbol=AAPL&resolution=D&from=1717200000&to=1718409600&token=<KEY>` -> expect 403/premium on free plan. Record raw status. Do NOT mark candle history as Finnhub-backed on free tier.
4. Only a paid Finnhub plan (or licensed candle feed) may be configured for candle history (`Finnhub:CandlesEnabled=true` only when plan supports it).

## AAPL VaR sanity reference / yfinance-vs-TwelveData reconciliation (2026-12-23)

**Observed (same AAPL, /api/v1/risk/advanced, 95% historical VaR):**
- `yfinance` (stored DB `daily_prices`, test DB): `var_historical_95 = 0.00049878` (0.0499%), source=`yfinance`, delayedFlag=true, 60 bars used (2026-10-24..2026-12-22).
- `twelvedata` (live API): `var_historical_95 = 0.02110087` (2.11%), source=`twelvedata`, delayedFlag=true, 251 bars (2025-12-23..2026-12-22).

**Root cause of ~40x gap (diagnosed):** the yfinance result was computed on **synthetic polluted test rows** in the local verification DB (inserted during live smoke): 60 perfectly linear rows (`206.0 down to 200.1`, step -0.1/day) => constant daily return ~-0.049%, return std `4.16e-6`, near-zero variance => tiny VaR. It was **not** a real yfinance market-data discrepancy.
- Stored DB (yfinance path) window: 60 bars, 2026-10-24..2026-12-22, distinct=60, dupes=0, zero-return-days=0, close_min=200.1 close_max=206.0, return_std=4.16e-06 (degraded/synthetic-flat).
- Twelve Data (real): 60 bars, 2026-09-29..2026-12-22, distinct=60, dupes=0, zero-return-days=0, close_min=326.57 close_max=358.54, return_std=0.01387, hist VaR95 ~1.90% (realistic).

**Which source is trustworthy (for this window):** Twelve Data (real market OHLCV, verified 200) is trustworthy for AAPL daily history. The DB `daily_prices` "yfinance" path is only as trustworthy as the ingested data; it must be refreshed from a real source and is now protected by a data-quality gate.

**Data-quality gate (implemented):** candle router flags a series as `Degraded` (not scored) when: insufficient bars (<20), duplicate-date ratio >5%, >80% zero-return days, or near-zero return variance (`return_std < 1e-5`) / non-positive closes. Router falls back to next healthier source; engine is never silently fed a flat/synthetic series.

## Data-source disclosure rule

- Every risk view and AI answer must show the underlying source.
- Quotes source must reflect actual provider used (`Finnhub` when verified, otherwise fallback labeled `yfinance (beta)` / unavailable).
- History source must reflect actual provider used (`yfinance (beta)` until licensed/paid candle feed configured).
- Delayed/EOD data must carry a **"delayed/EOD, not live"** badge/notice.
- AI answers/reports are grounded to tool output only; unavailable data is shown as unavailable.

## Launch blockers (must resolve before production launch)

1. **Replace yfinance beta fallback** with a licensed/contracted market-data provider for history/candles (SLA, terms, redistribution rights confirmed). Finnhub free candle endpoint is premium and not viable.
2. **Finnhub quote key**: VERIFIED (HTTP 200 quote). Keep key env-only; rotate if exposed.
3. **Finnhub candle plan decision**: candles are premium/403 on free plan (confirmed). Use paid Finnhub plan or licensed alternative for history; keep yfinance beta fallback until then (`Finnhub:CandlesEnabled=true` only with verified paid plan).
4. **News provider key/config**: configure and verify licensed news source if market_analyst is enabled for users.
5. **Fundamentals feed**: connect licensed fundamentals source or keep feature explicitly unavailable (no fabricated figures).
6. **Free-tier AI guard**: keep `Ai:*:FreeTier=true` until paid/no-training deployment is approved; real portfolio data must remain blocked under free tier.
7. **Legal/compliance review**: confirm data redistribution/display rights for all providers before public launch.

## AI provider status (2026-12-23)

| Provider | Model (configured default) | Key status | Live status | Notes |
|---|---|---|---|---|
| Groq (light tasks) | `openai/gpt-oss-120b` | Valid (direct `/openai/v1/models` => 200) | **VERIFIED (light task, live)** | Live `/api/v1/ai/ask` (dataScope=`synthetic`, question "any recent news for AAPL?") => HTTP 200, agent=`market_analyst` (Light), provider=`groq`, model=`openai/gpt-oss-120b`, grounded response (no fabricated news; "news feed not configured"). Previous retired default model returned 404 `model_not_found` for this key; replaced with available `openai/gpt-oss-120b`. |
| Gemini (complex tasks) | `gemini-flash-lite-latest` (default; verified working for provided key) | Valid (authenticated; `v1beta/models` listed, generateContent 200) | **VERIFIED (complex task, live, 2026-12-23)** | Live `/api/v1/ai/ask` ("what are my biggest risks?", dataScope=`synthetic`) => HTTP 200, agent=`portfolio_intelligence`, provider=`gemini`, model=`gemini-flash-lite-latest`, grounded answer citing tool-derived VaR/concentration/unavailable-risk reason. Key auth note: `gemini-2.5-flash` returned 404 "not available to new users" for this key (listed but not usable); `gemini-flash-lite-latest` returned 200. Runtime Gemini-only 404 fallback to Flash verified (configured `gemini-2.5-flash` => warning "Gemini model ... unavailable (404); retrying once with Flash fallback gemini-flash-lite-latest" => HTTP 200). No silent fallback to Groq. |


## Method sanity reference (live, AAPL 1Y window)

Source: `/api/v1/risk/advanced` (M4 engine), `source=twelvedata`, `dataSource=csv(stored_prices)`, window 2025-12-29 -> 2026-12-24 (same window, same series). All three methods computed by the engine (no silent substitution):

| Method | VaR 95 (1d) | CVaR 95 (1d) |
|---|---:|---:|
| Historical | 2.11% (`var_historical_95`) | 3.55% (`cvar_historical_95`) |
| Parametric (normal) | 2.54% (`var_parametric_95`) | 3.21% (`cvar_parametric_95`) |
| Monte Carlo (10k, seed=42) | 2.58% (`var_monte_carlo_95`) | 3.25% (`cvar_monte_carlo_95`) |

Notes: values are engine outputs (not hand-calculated). Monte Carlo is deterministic under fixed seed. Historical math unchanged (live-verified baseline 2.11%).

## Phase 6: Additional live-source adapters (2026, branch feature/live-market-phase6)

Built on the EXISTING streaming + candle pipeline (no rewrite of Phases 1-5). A tick source -> normalized Tick -> existing candle builder -> Redis -> SignalR. New providers add only a stream adapter + symbol mapping (+ history adapter for reconciliation).

### Asset-class routing (no silent substitution)

| Asset class / symbol | Streaming provider | History / gap-reconcile | Notes |
|---|---|---|---|
| US equities (e.g. AAPL) | `finnhub` (WS, one connection per provider, ref-counted) | configured history order (twelvedata/yfinance path) | Finnhub free tier delayed; never labeled live. |
| Crypto (e.g. BTCUSDT, BTC-USD) | `binance` (public WS, one connection per provider, ref-counted) | `binance` klines (public, no key) | Real-time trade stream; `delayed_flag=false`, `source=binance`. |
| Research (any, flag-gated) | `yahoo-research` (yfinance AsyncWebSocket) | `yahoo-research` (existing) | **DISABLED by default**. Enabled only when `Data:Streaming:AllowResearchSources=true` / `DATA_STREAMING_ALLOW_RESEARCH_SOURCES=true`. Never for production/paid tiers. |

Unsupported routing is rejected explicitly (HTTP 400 / ValueError) — never silently substituted.

### Binance (crypto, public market data, NO API key)

- WS: single persistent connection to `wss://stream.binance.com:9443/ws` (config `BINANCE_WS_URL`). Subscribe/unsubscribe via JSON `SUBSCRIBE`/`UNSUBSCRIBE` for `<pair>@trade` streams; ref-counted (N watchers => 1 upstream subscribe; last watcher unsubscribes).
- Symbol mapping: `BTC-USD` <-> `BTCUSDT` (stream uses lowercase `btcusdt@trade`). **USDT is a stablecoin quote asset, NOT USD** (documented). Canonical symbol preserved on emitted ticks.
- Tick normalization: `{symbol, provider="binance", price, volume(qty), ts_utc_ms(T), source="binance", delayed_flag=false, trade_id}`. Trade id used for dedupe.
- Reconnect: exponential backoff + jitter; re-subscribes all active symbols; logs gap with `fabricated_ticks=false`; gap reconciliation via klines (no fabricated ticks/candles).
- History/gap reconciliation: Binance klines adapter (`/api/v3/klines`, public, no key). Intervals: 1m,5m,15m,30m,1h,4h,1d,1w. Rate-limit (429/418) and region restriction (451) surfaced as explicit errors.
- Health/status: exposed in `/stream/status` and `/providers` with connection state, supported asset classes, intervals, delayed/live truth.

### Yahoo research stream (OPTIONAL, dev/research only)

- `yfinance` `AsyncWebSocket`, `source="yahoo-research"`, `delayed_flag=true`.
- Enabled only when research flag is on (`Data:Streaming:AllowResearchSources=true`); default off. Router refuses when off (`research_source_disabled`). Never selectable for production/paid tiers.
- Cumulative `day_volume` converted to per-tick deltas, clamped `>= 0`, reset on UTC day rollover (tested).

### Honesty / licensing notes (non-launch-blocking code, blocking for commercial use)

- Every tick/candle carries source + delayed_flag; delayed never labeled live. No fabricated ticks/candles/prices.
- Binance: public market-data endpoints, no key. **Licensing/terms/regional availability remain a launch gate** — confirm Binance market-data terms and regional access before any production/redistribution use. IP rate limits apply.
- Yahoo/yfinance: unofficial/research-only; not for paid redistribution/production.
- Finnhub single-connection invariant preserved.
