# Launch Readiness (refreshed)

**Status:** not commercially ready. Technical wiring/verification is incomplete for launch; non-code licensing/plan gates remain open.

## Architecture (final, two planes)

- **EOD/history plane:** `Data:History:Provider` router (`yfinance` beta default, `twelvedata` verified path) -> Phase 1 candle/history/quote APIs -> risk advanced path (`/api/v1/risk/advanced`) uses stored/provider candles; no fabricated series.
- **Live plane (Phase 2-5):** Finnhub WS (single upstream per key, ref-counted by Python `/subscriptions`) -> Python normalized tick -> Redis pub/sub (`market:tick:*`, `market:candle:live:*`, `market:candle:*`) -> ASP.NET `MarketRedisRelay` -> SignalR hubs. No replay; reconnect reconciles gaps via Phase 1 history (no carried/fabricated closes).
- **Frontend plane:** Next.js terminal (`/markets`) renders Phase 1 history + SignalR live candle updates/closes via Lightweight Charts; portfolio page shows debounced live valuation over `/hubs/portfolio`. Browser never computes market data.
- **Risk plane:** Existing Python gRPC engine only. Valuation (fast, debounced per portfolio) is separate from risk (slow, timer/explicit request). Risk is point-in-time (`asOf` + stale), never labeled live.

## Valuation / risk cadence contract

- Valuation: on tick/candle_close for held symbols, debounced (`PortfolioValuation:DebounceMilliseconds`, default 1000ms) => 1 `portfolioValue` push per portfolio per burst. Carries `asOfUtc`, `delayed`, `freshness`, `priceSource`.
- Risk: timer (`PortfolioValuation:RiskRecalcIntervalSeconds`, default 60s) or explicit `POST /api/v1/portfolios/{id}/risk/recalculate`. Never per tick. Reuses existing gRPC advanced-risk path; no risk math duplication.
- Honesty: delayed prices => valuation labeled delayed (never live). Risk never labeled live; stale when valuation newer than risk.

## Named technical debt (quarantined ArchitectureTests)

The 4 pre-existing EFCore-in-Api violations are quarantined by name (new violations fail tests):

| Quarantined type | Why | Fix path |
|---|---|---|
| `PortfolioRisk.Api.Controllers.PortfolioPerformanceController` | References EFCore directly in API | Move data access behind Application/Infrastructure service/repo; controller calls service only. |
| `PortfolioRisk.Api.Controllers.PortfolioTransactionsController` | References EFCore/DbContext directly in API | Move transaction queries/writes behind Application service + repository; remove DbContext from controller. |
| `PortfolioRisk.Api.Controllers.RiskRequestJson` / `RiskOrchestrationController+RiskRequestJson` | Static helper in API references EFCore/DbContext for enrichment | Move enrichment to Infrastructure/Application abstraction (e.g. `IAdvancedRiskRequestEnricher`) and inject into controller; keep controller thin. |

After fixes, remove names from `tests/PortfolioRisk.ArchitectureTests/ArchitectureTests.cs`, `Phase4aPortfolioArchitectureTests.cs`, and `AsyncProcessing/Phase4dAsyncArchitectureTests.cs`.

## Non-code launch gates (blocking)

- **Finnhub:** candles premium/403 on free tier; WS one-connection-per-key; delayed/restricted on free plan. Paid plan + redistribution/licensing terms required before production/redistribution.
- **Binance (Phase 6, crypto):** public market-data (no key) used for WS trades + klines reconciliation; real-time trades but **Binance market-data terms, attribution/redistribution rights, and regional availability (e.g. 451-restricted regions) must be confirmed before production/redistribution**. IP rate limits apply.
- **Yahoo research stream (Phase 6):** research-only, disabled by default (`Data:Streaming:AllowResearchSources=true` to enable dev-only). Not for production/paid tiers or redistribution.
- **TwelveData/yfinance:** TwelveData free tier is quota/terms-limited (review before paid redistribution). yfinance is unofficial/beta/EOD, no SLA — fallback only.
- **AI (Groq/Gemini):** keys must be env-only; free-tier guard ON (`Ai:FreeTierGuard=true`); paid plans required for production capacity/SLA. No hardcoded secrets.
- **Wiring 12/12:** `scripts/verify-wiring.ps1` must pass 12 PASS / 0 UNVERIFIED / 0 FAIL with real env-only keys before tagging.
- **Redis relay disconnect UX:** relay currently logs/halts on disconnect but does not emit explicit reconnect/Down state transition; no fabricated events, but operator UX hardening needed.
- **Security:** secrets env-only; no keys in source/logs; delayed-never-live everywhere; no fabricated series.

## Evidence

See `docs/VERIFICATION.md` for gate lines and local end-to-end QA evidence (2026-12-30). No commercial-readiness claim.