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
