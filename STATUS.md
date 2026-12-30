# STATUS (one page)

**Branch:** `feature/live-market-phase5` (Phase 5 committed/pushed: `3030ea9`, plus closeout commits `d26caf4`, `00d63b8`). No new features added.
**Commercial readiness:** NOT claimed. Licensing/plan gates remain (see LAUNCH_READINESS.md).

## Phase matrix

| Phase | Scope | State |
|---|---|---|
| 1 | Provider abstraction + historical OHLCV (market-data service) | committed/pushed (`9d08c7d`) |
| 2 | Single-connection upstream ingest + Redis tick fan-out | committed/pushed (`14bef3a`) |
| 3 | OHLCV candle engine + gap reconciliation + rollup | committed/pushed (`684679a`) |
| 4 | SignalR hub relay + live market terminal (Lightweight Charts) | committed/pushed (`44a5a11`) |
| 5 | Live portfolio valuation (debounced) + decoupled risk recalc (timer/explicit) + freshness contract | committed/pushed (`3030ea9`) |

## Fresh gate results (2026-12-30)

| Gate | Result |
|---|---|
| `dotnet build src/PortfolioRisk.sln -warnaserror --nologo` | 0 Warning(s), 0 Error(s) |
| `PortfolioRisk.Application.Tests` | 60 passed, 0 failed |
| `PortfolioRisk.Infrastructure.Tests` | 110 passed, 0 failed |
| `PortfolioRisk.ContractTests` | 28 passed, 0 failed |
| `PortfolioRisk.ArchitectureTests` | 21 passed, 0 failed (4 legacy EFCore-in-Api names quarantined; no new violations) |
| `services/market-data-service pytest -q tests` | 87 passed, 1 warning |
| `python-risk-engine pytest -q` | 86 passed, 1 warning |
| Frontend `npm test -- --watchAll=false` | 15 suites passed, 11 skipped; 57 tests passed, 119 skipped, 0 failed |
| Frontend `npx tsc --noEmit` | clean |

## Live QA evidence (local full stack, secrets redacted)

Stack: Postgres 127.0.0.1:15432, Redis 127.0.0.1:6379, risk engine 127.0.0.1:50051, market-data 127.0.0.1:8001, API 127.0.0.1:5280, frontend localhost:3000. Provider keys absent in shell (Gemini present; Finnhub/TwelveData/Groq absent) => provider-dependent paths exercised as honest degraded/unavailable.

- Register/login, create portfolio, add AAPL+MSFT holdings: PASS.
- History `GET /api/market/history/AAPL?interval=1d&range=1y`: 422 `insufficient_data`, 0 candles, `delayed=true` (no fabricated series). PASS (honest).
- MarketHub `/hubs/market` authenticated subscribe AAPL/1m: PASS (`subscribed:true, delayed:true`, no fabricated events).
- Redis pub/sub relay plumbing: candle_update + candle_close published to Redis (1 subscriber = relay) — PASS (plumbing). No real Finnhub WS (missing key).
- Refcount: 2 subscriptions => `subscriptions.AAPL.finnhub=2`, `activeSubscriptions=1`, provider down `missing_api_key`. PASS (N watchers = 1 upstream subscription).
- Valuation `GET /api/v1/portfolios/{id}/valuation`: PASS (honest no-price snapshot; risk `risk_not_computed`).
- Risk recalc explicit: 503 unavailable (no stored price series). PASS (honest, no fabricated risk).
- Tenant isolation: second user GET portfolio/valuation => 404. PASS.
- Redis stop/start: no fabricated events; relay did not emit explicit reconnect/Down state on silent disconnect (limitation). PARTIAL.
- Frontend served (Next ready). Browser screenshot automation not run.

## Known debt

- 4 quarantined ArchitectureTests (EFCore-in-Api): `PortfolioPerformanceController`, `PortfolioTransactionsController`, `RiskRequestJson`/`RiskOrchestrationController+RiskRequestJson` — fix paths in LAUNCH_READINESS.md.
- Redis relay lacks explicit disconnect/reconnect state emission on silent Redis disconnect (no fabrication; UX/ops hardening needed).
- Browser-driven UI screenshot automation not captured in this headless pass (frontend served; tests/tsc/build green).

## Closeout fixes (committed)

- `d26caf4` `Phase 5: accept redis:// URLs in market relay for local config`
- `00d63b8` `Phase 5: valuation freshness=unknown when no price (no fake live)` (no priced holdings => freshness unknown, marketValue null, no Live badge).

## Non-code launch gates (blocking)

- Finnhub paid plan + licensing/redistribution terms (candles 403 on free tier; WS 1-conn/key; delayed/restricted free tier).
- TwelveData/yfinance terms/quota/SLA review before paid redistribution.
- AI keys env-only; free-tier guard ON; paid Groq/Gemini plans for production.
- Wiring: `scripts/verify-wiring.ps1` must pass **12 PASS / 0 UNVERIFIED / 0 FAIL** with real env-only keys before tagging.
- Tag `v1.0.0-live-market` NOT created (wiring 12/12 not evidenced in this shell).