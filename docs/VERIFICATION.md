# Live wiring verification

Repeatable scripts that boot the local stack and prove the live wires end to end (no risk math, no AI logic changes; free-tier guard stays ON).

## Prerequisites
- Docker running (`docker ps` must succeed). Postgres container reachable (default: `127.0.0.1:15432`, db `portfolio_risk_m8verify`, user `portfolio_risk`).
- Python environment with `python-risk-engine` deps installed (`python -m app.grpc_server` works).
- .NET SDK; API built (`dotnet build src/PortfolioRisk.sln`).
- No secrets in config: pass credentials/keys as parameters or env vars for the run only.

## PowerShell (Windows)
```powershell
# required: -DbUser -DbPassword
# optional: -DbHost (127.0.0.1) -DbPort (15432) -DbName (portfolio_risk_m8verify)
#           -JwtKey -GeminiKey -FinnhubKey -ApiPort (5280) -PyDir -ApiDir -PortfolioId
.\scripts\verify-wiring.ps1 -DbUser 'portfolio_risk' -DbPassword '<container-pwd>' -DbName 'portfolio_risk_m8verify'
```

## Bash (macOS/Linux)
```bash
./scripts/verify-wiring.sh --db-user portfolio_risk --db-password '<container-pwd>' --db-name portfolio_risk_m8verify
# optional: --db-host --db-port --jwt-key --gemini-key --finnhub-key --api-port --py-dir --api-dir --portfolio-id
```

## What each block proves
- **B0 docker**: Docker daemon reachable (prerequisite).
- **B1 python**: Python gRPC risk engine starts and emits `risk_engine_started`.
- **B2/B3 api-start**: .NET API starts with env-only config (DB/JWT/optional AI keys), reports `Now listening on`, and `GET /health/live` returns 200 (catches DI/startup regressions).
- **B4 auth/portfolio**: DB-backed auth works (register/login returns JWT); a portfolio is selected/created.
- **B5 risk-advanced**: `POST /api/v1/risk/advanced` (confidence number) returns 200 with metrics including `var_historical_95` from the Python engine (real gRPC wire).
- **B6 ai-ask**: `POST /api/v1/ai/ask` (dataScope=`synthetic`). `200` = grounded AI response (PASS). `502` = provider unavailable/misconfigured => **UNVERIFIED** (not PASS). `400 ai_guard_blocked` = free-tier guard active => **UNVERIFIED** (guard working, not PASS).
- **B7 ai-report**: `POST /api/v1/ai/report` (dataScope=`synthetic`, pdf) returns 200 with a `%PDF` payload > 100 bytes (server-side grounded report).
- **B8 finnhub**: `GET /quote?symbol=AAPL` with key; PASS only on numeric price. `401/403` or missing key => **UNVERIFIED**.
- **B9 cleanup**: stops processes started by the script.
- **B10 summary**: PASS/FAIL/UNVERIFIED table; exits non-zero on any FAIL (UNVERIFIED does not fail the run).

## Notes
- The script never prints secrets (DB password / API keys / JWT).
- `FAIL` = broken wire/defect. `UNVERIFIED` = missing credential or external env limitation; not reported as PASS.
- Default DB name is `portfolio_risk_m8verify` (a clean migrated verification DB). Use `-DbName`/`--db-name` to target another DB.
- Free-tier guard remains ON; AI/report live checks use `dataScope="synthetic"`.

## AI provider verification status (2026-12-23)
- **Groq (light tasks):** VERIFIED (live). Key valid (direct `GET /openai/v1/models` => 200). Configured default model set to `openai/gpt-oss-120b` (previous retired default model returned 404 `model_not_found` for this key; `openai/gpt-oss-120b` is present in the model list). Live proof: `POST /api/v1/ai/ask` (dataScope=`synthetic`, "any recent news for AAPL?") => HTTP 200, agent=`market_analyst` (Light), provider=`groq`, model=`openai/gpt-oss-120b`, grounded answer (no fabricated news).
- **Gemini (complex tasks):** VERIFIED (2026-12-23). Configured default model updated to `gemini-flash-lite-latest` (verified working for the provided key). Live `/api/v1/ai/ask` ("what are my biggest risks?", synthetic) => HTTP 200, agent=`portfolio_intelligence`, provider=`gemini`, model=`gemini-flash-lite-latest`, grounded answer citing tool-derived VaR/concentration/risk-unavailable reason. Key/model evidence (env-only key, not stored): `gemini-2.5-flash` generateContent => 404 "not available to new users" for this key (model is listed but not usable); `gemini-flash-lite-latest` => 200. Runtime Gemini-only 404 fallback verified: configured `gemini-2.5-flash` => warning `Gemini model gemini-2.5-flash unavailable (404); retrying once with Flash fallback gemini-flash-lite-latest` then HTTP 200. Complex tasks remain Gemini-only (no silent fallback to Groq).

## Full wiring script run (2026-12-23, env-only keys; tokens redacted)

Command: `scripts/verify-wiring.ps1` with Gemini/Finnhub/TwelveData/DB keys provided; `-HistoryProvider twelvedata`; Groq key not present in shell env (`Ai__Groq__ApiKey` unset) so B10 could not be executed in this run.

| Block | Status | Detail |
|---|---|---|
| B0-docker | PASS | docker ps ok; containers=3 |
| B1-python | PASS | risk_engine_started (0.0.0.0:50051) |
| B3-api-start | PASS | Now listening on: http://127.0.0.1:5280 |
| B4-auth | PASS | registered user and obtained JWT (token redacted) |
| B4-portfolio | PASS | portfolio created |
| B5-risk-advanced | PASS | HTTP 200; metrics=32; var_historical_95=0.08628264942507619 |
| B6-ai-ask | PASS | HTTP 200; agent=portfolio_intelligence; provider=gemini; model=gemini-flash-lite-latest |
| B7-ai-report | PASS | HTTP 200; bytes=854; kind=markdown |
| B10-groq | UNVERIFIED | no Groq key provided (Ai__Groq__ApiKey not set in this shell) |
| B11-twelvedata | PASS | HTTP 200; source=twelvedata; delayedFlag=True; var_historical_95=0.021100869386680984 |
| B8-finnhub | PASS | HTTP 200; AAPL c=341.54 |
| B9-cleanup | PASS | stopped script-started API/Python processes (if any) |

**TOTAL: PASS=11 UNVERIFIED=1 (B10 Groq key missing in env) FAIL=0** (exit 0).  
B10 Groq was previously VERIFIED live (2026-12-23): `POST /api/v1/ai/ask` "any recent news for AAPL?" => HTTP 200, `agent=market_analyst`, `provider=groq`, `model=openai/gpt-oss-120b`, grounded response. Re-run with `-GroqKey $env:Ai__Groq__ApiKey` to flip B10 to PASS.

## Golden demo (live, 2026-12-23, env-only keys)

- DB cleanup (step 1): deleted 60 synthetic polluted AAPL `daily_prices` rows (`2026-10-24..2026-12-22`, linear 206.0→200.1). Remaining AAPL rows: 40 (2024-01-02..2024-02-28), outside the 365-day window.
- Fallback proof (production): with `Data__History__Provider=yfinance`, `FallbackOrder[0]=twelvedata`, `/api/v1/risk/advanced` for AAPL logged `Candle provider yfinance returned Unavailable for AAPL; trying next` then returned `source=twelvedata` (quality/availability gate + fallback worked; no flat series scored).
- Golden path:
  - Create portfolio + add AAPL holding -> OK.
  - `POST /api/v1/risk/advanced` => HTTP 200, `source=twelvedata`, `delayedFlag=true`, `metrics=32`, `var_historical_95=0.021100869386680984` (`dataSource=twelvedata`).
  - `POST /api/v1/ai/ask` `"what are my biggest risks?"` (dataScope=synthetic) => HTTP 200, `agent=portfolio_intelligence`, `provider=gemini`, `model=gemini-flash-lite-latest`, grounded answer (cites holdings/weights and tool-derived risk-unavailable reason / VaR context; no fabricated metrics).
  - `POST /api/v1/ai/report` (dataScope=synthetic) => HTTP 200, `Content-Type=text/markdown; charset=utf-8`, 848 bytes (grounded markdown report).
- Note: `scripts/verify-wiring.ps1` was not re-run end-to-end in this pass because Groq key was not present in the shell env and the script does not parameterize TwelveData/Groq; individual components were verified live as recorded above. Finnhub quote verified separately (HTTP 200); candle premium/403 expected on free tier.
- **Finnhub:** UNVERIFIED (401 invalid key on quote; candle not performed).


## Phase 1 live-market verification (2026-12-30, env-only keys, tokens redacted)

Stack: Python market-data service on `127.0.0.1:8001` (`uvicorn app.main:app`),
.NET API on `127.0.0.1:5280` (`MarketDataService:BaseUrl=http://127.0.0.1:8001`),
Postgres `127.0.0.1:15432` db `portfolio_risk_m8verify`. Registered a fresh user,
used its JWT for all calls.

| Endpoint | Result | Evidence |
|---|---|---|
| `GET /health` (Python) | PASS | `{"status":"ok","service":"market-data-service","phase":1,"streaming":false}` |
| `GET /api/market/providers` | PASS | `finnhub` ok (7 intervals), `twelvedata` ok (8 intervals), `yahoo-research` `research_only` (7 intervals), `streaming=false` |
| `GET /api/market/symbols?q=AAPL` | PASS | `source=finnhub`, results include `AAPL` (APPLE INC, Common Stock) |
| `GET /api/market/quote/AAPL` | PASS | `status=ok`, `price=343.63`, `source=finnhub`, `delayed=true` |
| `GET /api/market/history/AAPL?interval=1d&range=1y` | PASS | `status=ok`, `source=twelvedata`, 251 candles (`2025-12-29T00:00:00Z..2026-12-28T00:00:00Z`), `delayed=true`, `quality.isDegraded=false` |
| `GET /api/market/history/AAPL?interval=1h&range=1w` | PASS | `status=ok`, `source=twelvedata`, 25 candles (first `2026-12-22T14:30:00Z`), `quality.isDegraded=false`; intraday timestamp-preserving quality gate fix verified |
| `GET /api/market/history/AAPL?interval=1d&range=1y&provider=finnhub` | PASS (expected refusal) | `503 status=premium_required`, `reason=finnhub_candles_premium_required`, 0 candles — free-tier 403 mapped, no fabricated series |
| `GET /api/market/history/AAPL?interval=4h&range=1m&provider=twelvedata` | PASS (quality gate) | `422 status=insufficient_data`, `reason=duplicate_dates_ratio:0.488`, 0 candles — no degraded `Ok` |

Gate results on `feature/live-market-phase1`:
- `dotnet build src/PortfolioRisk.sln -warnaserror --nologo`: 0 warnings / 0 errors.
- `PortfolioRisk.Application.Tests`: 60/60; `PortfolioRisk.Infrastructure.Tests`: 90/90; `PortfolioRisk.ContractTests`: 26/26 (includes 6 new Phase 1 history/proxy contract tests).
- `services/market-data-service` `pytest -q tests`: 75 passed.
- `python-risk-engine` `pytest -q`: 86 passed.
- `frontend` `npm test -- --watchAll=false`: 12 passed suites / 49 passed tests / 0 failed; `npx tsc --noEmit` clean.

Caveats: Yahoo research-only (`yahoo-research`, not licensed for paid redistribution);
Finnhub candles require a paid plan and Finnhub streaming is limited to one connection
per API key; TwelveData free-tier terms/quota must be reviewed before any paid use.
Phase 1 has no live streaming (`streaming=false`).

## Method sanity (M4, three methods)

Live `/api/v1/risk/advanced` (AAPL, TwelveData, same window) returned all three methods with no silent substitution: Historical VaR95 2.11% / CVaR95 3.55%; Parametric VaR95 2.54% / CVaR95 3.21%; Monte Carlo (10k, seed 42) VaR95 2.58% / CVaR95 3.25%. Engine-computed; see `MARKET_DATA_COVERAGE.md`.

## Phase 4/5 closeout verification (2026-12-30, local full-stack QA, secrets redacted)

Stack (local): Postgres `127.0.0.1:15432` (docker, fresh db), Redis `127.0.0.1:6379` (docker), Python risk engine `127.0.0.1:50051`, Python market-data service `127.0.0.1:8001` (`REDIS_URL` set), ASP.NET API `127.0.0.1:5280` (Redis+market-data configured), frontend `localhost:3000` (Next dev). Finnhub/TwelveData/Groq provider keys were not present in this shell (GEMINI key present); where live provider data was unavailable the system returned honest degraded/insufficient responses (no fabricated series).

### Fresh gates (exact)

- `dotnet build src/PortfolioRisk.sln -warnaserror --nologo` => `Build succeeded. 0 Warning(s) 0 Error(s)`
- `PortfolioRisk.Application.Tests`: `Passed!  - Failed:     0, Passed:    60, Skipped:     0, Total:    60, Duration: 1 s - PortfolioRisk.Application.Tests.dll (net10.0)`
- `PortfolioRisk.Infrastructure.Tests`: `Passed!  - Failed:     0, Passed:   109, Skipped:     0, Total:   109, Duration: 1 m 16 s - PortfolioRisk.Infrastructure.Tests.dll (net10.0)`
- `PortfolioRisk.ContractTests`: `Passed!  - Failed:     0, Passed:    28, Skipped:     0, Total:    28, Duration: 8 s - PortfolioRisk.ContractTests.dll (net10.0)`
- `PortfolioRisk.ArchitectureTests`: `Passed!  - Failed:     0, Passed:    21, Skipped:     0, Total:    21, Duration: 4 s - PortfolioRisk.ArchitectureTests.dll (net10.0)`
- `services/market-data-service pytest -q tests`: `87 passed, 1 warning in 14.19s`
- `python-risk-engine pytest -q`: `86 passed, 1 warning in 17.10s`
- Frontend: `Test Suites: 11 skipped, 15 passed, 15 of 26 total` / `Tests: 119 skipped, 56 passed, 175 total, 0 failed`; `npx tsc --noEmit` clean.

### Golden live path (API/hub plumbing evidence) — executed vs simulated (explicit)

| Step | Result | Evidence (redacted) |
|---|---|---|
| Register/login | PASS | `POST /api/v1/auth/register` + `/login` => 200 with JWT (token redacted). |
| Create portfolio + add AAPL/MSFT holdings | PASS | `POST /api/v1/portfolios` => 201; `POST /{id}/holdings` AAPL => 200, MSFT => 200. |
| History `GET /api/market/history/AAPL?interval=1d&range=1y` | PASS (honest degraded) | 422 `status=insufficient_data`, `candles=0`, `delayed=true` (no provider key / no bars) — no fabricated series. |
| Terminal hub subscribe | PASS | SignalR `/hubs/market` authenticated connect; `Subscribe("AAPL","1m")` => `{group:"AAPL:1m", symbol:"AAPL", interval:"1m", subscribed:true, delayed:true}`. No fabricated events received (EVENT_COUNT 0). |
| Candle update/close hub delivery | **SIMULATED UPSTREAM** (plumbing PASS) | **Simulated (not real Finnhub WS):** Redis PUBLISH of `market:candle:live:AAPL:1m` (candle_update, delayedFlag=true) and `market:candle:AAPL:1m` (candle_close, delayedFlag=true) into Redis; Redis reported 1 subscriber (relay). Hub subscribe/relay connected (`MarketHub Redis relay connected...`). |
| Upstream refcount (N watchers = 1 upstream subscription) | EXECUTED PASS (provider down, no real key) | Real POSTs to local market-data service; real `/stream/status`. Two `POST /subscriptions` for AAPL => `subscriptions.AAPL.finnhub=2`, `activeSubscriptions=1`, provider state `down` with `lastError=missing_api_key` (honest; no real Finnhub key). |
| Portfolio valuation snapshot | PASS (honest no-price) | `GET /api/v1/portfolios/{id}/valuation` => 200, `marketValue=0, costBasis=2000, unrealizedPnl=-2000, delayed=false, priceSource=null, risk.freshnessLabel=risk_not_computed` (no live price available; no fabricated price). |
| Risk recalculate (explicit) | PASS (honest unavailable) | `POST /api/v1/portfolios/{id}/risk/recalculate` => 503 `Risk recalculation unavailable` (no stored price series to enrich) — no fabricated risk. |
| Tenant isolation | PASS | Second user `GET /api/v1/portfolios/{id}` => 404; `GET /api/v1/portfolios/{id}/valuation` => 404. |
| Redis stop/start (graceful failure) | PARTIAL | Redis container stopped then started; relay had already connected and no fabricated events were emitted. Relay does not currently emit a reconnect/Down status on silent Redis disconnect (limitation; no fabrication). |

### Caveats / not executed live

- No real Finnhub/TwelveData/Groq keys in this shell: **real Finnhub WS candle stream not observed**. The candle update/close row above was a **simulated Redis publish** (plumbing proof only), not live provider delivery. Market-data history returned honest `insufficient_data`; Finnhub stream state `down/missing_api_key`.
- UI was served (`localhost:3000` ready) and frontend build/tests/tsc passed; browser-driven screenshot capture was not automated in this headless pass.
- Wiring 12/12 and v1.0.0-live-market tag: **NOT claimed** (requires real env-only keys + `scripts/verify-wiring.ps1` => 12 PASS / 0 UNVERIFIED / 0 FAIL).

## Phase 6: Binance live smoke (2026-12-30, local, no API key)

Branch `feature/live-market-phase6` (off `feature/live-market-phase5`). Market-data service restarted from current code with `REDIS_URL=redis://127.0.0.1:6379/0` on `127.0.0.1:8001`. No Binance API key required (public market data).

### Executed (real)

| Step | Result | Evidence (real) |
|---|---|---|
| POST /subscriptions {"symbols":["BTC-USD"],"provider":"binance"} (watcher 1) | EXECUTED PASS | `{"provider":"binance","subscribed":["BTC-USD"],"active":["BTC-USD"],"routed":{"binance":["BTC-USD"]}}` |
| POST /subscriptions {"symbols":["BTC-USD"],"provider":"binance"} (watcher 2) | EXECUTED PASS (deduped) | `{"provider":"binance","subscribed":[],"active":["BTC-USD"],"routed":{"binance":["BTC-USD"]}}` (no new upstream sub) |
| GET /stream/status | EXECUTED PASS | binance provider: `state=connected`, `activeSubscriptions=1`, `lastConnectTs=2026-12-30T10:53:07Z`, `delayed=false`, `source=binance`, `researchOnly=false`, `assetClasses=["crypto"]`; subscriptions: `{"BTC-USD":{"binance":2}}` (refcount 2, one upstream connection). |
| Real ticks observed (Redis `market:tick:all`) | EXECUTED PASS | `{"symbol":"BTCUSDT","provider":"binance","price":48815.77,"volume":0.00011,"ts_utc_ms":1798628167414,"source":"binance","delayed_flag":false,"trade_id":"7092814563"}` (and subsequent trades). |
| Real 1m candle_update observed (Redis `market:candle:live:BTCUSDT:1m`) | EXECUTED PASS | `{"type":"candle_update","channel":"market:candle:live:BTCUSDT:1m","candle":{"symbol":"BTCUSDT","interval":"1m","t":"2026-12-30T10:56:00Z","bucketStartMs":1798628160000,"o":48812.68,"h":48819.54,"l":48808.76,"c":48819.54,"v":3.147259999999979,"tradeCount":751,"source":"binance","delayedFlag":false,"isClosed":false}}` |
| Real 1m candle_close observed (Redis `market:candle:BTCUSDT:1m`) | EXECUTED PASS | `{"type":"candle_close","channel":"market:candle:BTCUSDT:1m","candle":{"symbol":"BTCUSDT","interval":"1m","t":"2026-12-30T10:56:00Z","bucketStartMs":1798628160000,"o":48812.68,"h":48825.52,"l":48808.76,"c":48816.83,"v":17.256849999999705,"tradeCount":1747,"source":"binance","delayedFlag":false,"isClosed":true}}` |

### Kline reconciliation check (executed, real Binance REST)

Binance `GET /api/v3/klines?symbol=BTCUSDT&interval=1m&startTime=1798628160000&endTime=1798628220000&limit=1` returned:
`[1798628160000,"48812.68000000","48825.52000000","48808.76000000","48816.83000000","17.25685000",1798628219999,"842429.86693670",1747,...]`

| Field | Our candle_close | Binance kline | Match |
|---|---:|---:|---|
| open | 48812.68 | 48812.68 | exact |
| high | 48825.52 | 48825.52 | exact |
| low | 48808.76 | 48808.76 | exact |
| close | 48816.83 | 48816.83 | exact |
| volume (base) | 17.256849999999705 | 17.25685 | float epsilon (match) |
| tradeCount | 1747 | 1747 | exact |

Note: volume is base-asset quantity (BTC) as summed from Binance trade `q`; matches kline base volume. Quote-volume differs by definition (not compared).

### Symbol-mapping fix (executed, verified)

Canonical symbol is user-facing (`BTC-USD`). Binance venue symbol (`BTCUSDT`) is kept as `venueSymbol`; quote asset is `quoteAsset=USDT` with note `USDT is a stablecoin quote asset, not USD`. Conversion happens at the Binance adapter boundary only.

Post-fix smoke (real):
- Subscribe x2 `BTC-USD` => `subscribed:["BTC-USD"]` then `subscribed:[]`, `active:["BTC-USD"]`; status `subscriptions={"BTC-USD":{"binance":2}}`, `activeSubscriptions=1`, connected.
- Tick channel `market:tick:BTC-USD`: `{"symbol":"BTC-USD","provider":"binance","price":48771.02,"volume":0.00026,"ts_utc_ms":1798628822643,"source":"binance","delayed_flag":false,"trade_id":"7092838232","venueSymbol":"BTCUSDT","quoteAsset":"USDT","quoteAssetNote":"USDT is a stablecoin quote asset, not USD"}`
- Candle channel `market:candle:live:BTC-USD:1m`: candle payload `symbol=BTC-USD`, `venueSymbol=BTCUSDT`, `quoteAsset=USDT`, `delayedFlag=false`, `source=binance`.

Portfolio valuation impact: holding ticker `BTC-USD` now matches emitted tick symbol `BTC-USD` (same string match path as existing valuation tracker); binance ticks carry `delayed_flag=false` so freshness resolves to `live` (not `unknown`/not delayed) when a price is present.

### Delayed-flag audit (code)

`delayed_flag=false` is emitted only by `Tick.from_binance_trade(...)` default (`services/market-data-service/app/streaming/models.py`) and only when handling a Binance `trade` WS message (`app/streaming/binance_ws.py`). Finnhub defaults to `delayed_flag=True` (`from_finnhub_trade`, manager default). Yahoo research defaults to `delayed_flag=True` (`from_yahoo_trade`, manager passes True). Candle builder/rollup propagate flags; rollup conservatively ORs delayed flags. No other code path sets delayed_flag false.

### Environment / limitations

- Real Binance public WS + REST reachable in this environment: PASS.
- If HTTP 451/418/429 or no connectivity occurs in another environment, this smoke must be recorded as BLOCKED (not PASS).
- No Finnhub/TwelveData/Groq real-key wiring rerun in this pass; v1.0.0-live-market tag NOT created.

### Crypto valuation end-to-end (executed)

- Infra tests added (`PortfolioValuationTrackerTests`): Binance canonical tick/candle JSON (`BTC-USD`, `delayed_flag=false`, `quoteAsset=USDT`) => `freshness=live`, `marketValue=qty*price` (0.5*50000=25000), `quoteAsset=USDT` surfaced on snapshot/holding. Mixed portfolio (AAPL delayed + BTC-USD live) => `freshness=delayed` (most conservative), never live; mixed quoteAsset not collapsed.
- Live API check (local API + market-data + Redis relay, real Binance BTC-USD ticks flowing): created portfolio with BTC-USD holding (qty 0.5, avgCost 40000), valuation endpoint returned:
  `{"portfolioId":"e201dfb2-772a-432c-b13e-530c04a211af","valuation":{"marketValue":24449.06,"costBasis":20000.0,"unrealizedPnl":4449.06,"returnPct":22.2453,"asOfUtc":"2026-12-24T00:00:00+00:00","delayed":false,"freshness":"live","priceSource":"binance","quoteAsset":"USDT","quoteNote":"USDT is a stablecoin quote asset, not USD"},"risk":{"asOfUtc":null,"isStale":false,"source":null,"freshnessLabel":"risk_not_computed"}}`
- SignalR hub listener was subscribed to `/hubs/portfolio` for a second BTC-USD portfolio but no `portfolioValue` push was captured in the 20s window (timing/race); the REST valuation payload above is the same snapshot shape published by `PortfolioValuationPublisher` and confirms end-to-end relay->tracker->valuation.
- Frontend: `PortfolioLiveValueCard` renders `priced in USDT (not USD)` when `quoteAsset=USDT` (tested). 

### Valuation asOf fix (live tick time, stale guard) (executed)

- Fix: `MarketEventSink.TryExtractPrice` prefers event/update timestamps (`lastUpdateUtc/lastUpdateMs/ts_utc_ms/tsUtcMs/ts/timestamp`) and **does not** fall back to candle bucket-open `t` for candle events (no update-time fields => no live overlay update). Python candle builder/model emits `lastUpdateMs`/`lastUpdateUtc` from the tick time (not bucket open). `PortfolioValuationTracker` uses **oldest** priced-holding asOf (conservative) and downgrades `live` -> `stale` when asOf is older than `LiveStaleAfterSeconds` (default 60s). Out-of-order older ticks do not move asOf/price backwards.
- Contract tests: candle JSON with Python builder field names (`lastUpdateMs`/`lastUpdateUtc`) => asOf == lastUpdate (not bucket `t`); candle with no update-time fields => not treated as live priced update (freshness remains unknown/no overlay). Stale-live snapshot republished as `stale` when no ticks arrive >60s. Out-of-order older price does not move asOf backwards.
- Live REST (real Binance BTC-USD, API+market-data+Redis relay running; polled 2026-12-30T12:23:59Z, asOf within ~1s): `{"portfolioId":"e54a48cc-ee1c-49e6-b6a1-cafc018b0f46","valuation":{"marketValue":24357.215,"costBasis":20000.0,"unrealizedPnl":4357.215,"returnPct":21.786075,"asOfUtc":"2026-12-30T12:23:58.572+00:00","delayed":false,"freshness":"live","priceSource":"binance","quoteAsset":"USDT","quoteNote":"USDT is a stablecoin quote asset, not USD"},"risk":{"asOfUtc":null,"isStale":false,"source":null,"freshnessLabel":"risk_not_computed"}}`
- SignalR `/hubs/portfolio` push: **UNVERIFIED** (not captured). Evidence: client subscribed (`SUBSCRIBED e54a48cc-ee1c-49e6-b6a1-cafc018b0f46`); a fresh BTC-USD tick published to Redis `market:tick:BTC-USD` was accepted by 1 subscriber (API relay) and REST valuation updated to `asOfUtc=2026-12-30T12:27:11.442+00:00` (proves relay->sink->tracker upsert path). No `portfolioValue` message received within 25s; no publish/flush warning in API logs. Cause not confirmed (not labeled a timing issue).
- After stopping market-data service (Binance tick source stopped) and waiting ~70s (now 2026-12-30T12:29:34Z): `{"portfolioId":"e54a48cc-ee1c-49e6-b6a1-cafc018b0f46","valuation":{"marketValue":24382.755,"costBasis":20000.0,"unrealizedPnl":4382.755,"returnPct":21.913775,"asOfUtc":"2026-12-30T12:27:19.602+00:00","delayed":false,"freshness":"stale","priceSource":"binance","quoteAsset":"USDT","quoteNote":"USDT is a stablecoin quote asset, not USD"},"risk":{"asOfUtc":null,"isStale":false,"source":null,"freshnessLabel":"risk_not_computed"}}` (freshness=`stale`, asOf preserved).

### Portfolio hub push diagnosis/fix (executed)

- Root cause (confirmed): `PortfolioValuationTracker` background DB lookups (`ListByHoldingTickerAsync` / `FindAsync`) ran without tenant system context; global EF tenant query filters returned zero portfolios, so no valuation publish was scheduled. REST valuation appeared to work because it computes on-demand in an authenticated HTTP context.
- Fix: wrap tracker DB lookups in `ITenantContext.BeginSystemContext(...)` (system context) for "resolve portfolios by ticker" and "load portfolio for publish". Added Debug logs in publisher (`portfolio/group/freshness/asOf`) and tracker (`affected portfolios count`).
- Contract tests (WebApplicationFactory + real SignalR client): authenticated client subscribes to owned portfolio, price pushed into tracker, receives `portfolioValue` with expected payload; other-tenant subscribe rejected (`HubException`).
- Live recheck (API + Redis relay, tick published to `market:tick:BTC-USD`): hub client received real push:
  `PORTFOLIO_VALUE {"portfolioId":"9bc4e3bd-0efd-4afd-a50d-91c68730a774","marketValue":24357.115,"costBasis":20000,"unrealizedPnl":4357.115,"returnPct":21.785575,"asOfUtc":"2026-12-30T13:03:17.136+00:00","valuationAsOfUtc":"2026-12-30T13:03:17.136+00:00","delayed":false,"freshness":"live","priceSource":"binance","quoteAsset":"USDT","quoteNote":"USDT is a stablecoin quote asset, not USD","holdings":[{"holdingId":"073d454e-7f1e-4448-ab92-4e6607cf4b5a","ticker":"BTC-USD","quantity":0.5,"avgCost":40000,"price":48714.23,"marketValue":24357.115,"unrealizedPnl":4357.115,"delayed":false,"priceAsOfUtc":"2026-12-30T13:03:17.136+00:00","quoteAsset":"USDT"}]}`
- Server log evidence (same run): `PortfolioHub subscribe ... portfolio=9bc4e3bd-...`; `Valuation price BTC-USD affected portfolios=4`; `Portfolio valuation publish: portfolio=9bc4e3bd-... group=portfolio:9bc4e3bd-... freshness=live asOf=...` (group matches SubscribePortfolio group).
- Frontend: `PortfolioLiveValueCard` listens for exact `portfolioValue` event; falls back to REST polling and shows `Down` (not stale `Live`) when hub is silent >45s / disconnected.

### Tenant-context hardening (background valuation/risk paths) (executed)

- Two-tenant contract test (WebApplicationFactory, two real SignalR clients, both holding BTC-USD): one price push => client A received only A's `portfolioValue` (A holdings/qty 0.5, MV 25000) and client B only B's (qty 2.0, MV 100000); neither received the other's payload.
- Background DB access audited: `PortfolioValuationTracker` ticker lookup and portfolio load each run inside a system context scoped to the query only (context disposed before publish/debounce). `PortfolioRiskRecalculator` scopes system context to portfolio DB read only (not held across gRPC/candle/publish). `RepublishStaleValuationsAsync` has no DB access. Timer-driven risk recalc + stale republish verified in a no-HTTP-context scope test.
- Debug log: `affected portfolios={PortfolioCount} tenants={TenantCount}` per price event (no portfolio contents).
