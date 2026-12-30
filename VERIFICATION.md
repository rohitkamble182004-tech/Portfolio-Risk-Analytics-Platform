# Verification Notes

## Phase 5 — Live portfolio valuation + decoupled risk recalculation (`feature/live-market-phase5`)

No risk math changes. Reuses the existing Python/gRPC advanced-risk path (`IPortfolioRiskRecalculator` -> `RiskEngineGrpcClient.CalculateAdvancedRiskAsync`).

### Valuation vs risk cadence

| Path | Trigger | Cadence | What it computes |
|---|---|---|---|
| Fast path (valuation) | Market tick / candle close for a symbol held by a portfolio | Debounced per portfolio (default 1000ms, `PortfolioValuation:DebounceMilliseconds`) — N price events in a burst => 1 valuation broadcast per portfolio | `marketValue = sum(qty * latest_price)`, unrealized P&L, per-holding values. No risk math. |
| Slow path (risk) | Timer (`PortfolioValuation:RiskRecalcIntervalSeconds`, default 60s) for stale/dirty portfolios, or explicit user request `POST /api/v1/portfolios/{id}/risk/recalculate` | Never per tick; timer/explicit only | Existing advanced risk via gRPC engine (VaR/CVaR/Sharpe/etc.). No duplicated risk math. |

### Freshness contract (honesty)

- Every number carries an `asOf` timestamp and a freshness label.
- Valuation: `valuationAsOfUtc` + `freshness = live|delayed` + `delayed` boolean + `priceSource`. If live prices are delayed (free tier), valuation is labeled **delayed**, never live.
- Risk: `riskAsOfUtc` + `isStale` + `freshnessLabel` (`computed|stale|risk_not_computed`). Risk is **point-in-time** and is never presented as "live". When valuation is newer than risk, risk is marked stale (`risk as of <time> (stale vs valuation)`).
- Frontend shows two distinct clocks (valuation/price as-of and risk as-of) and a stale indicator when risk is older than valuation.

### SignalR contract

- Hub: `/hubs/portfolio` (`[Authorize]`). Client calls `SubscribePortfolio(portfolioId)` / `UnsubscribePortfolio(portfolioId)`.
- Group: `portfolio:{portfolioId}`. Join requires portfolio ownership in caller's organization (tenant isolation enforced server-side; user B cannot join user A's portfolio group).
- Server pushes:
  - `portfolioValue` `{ portfolioId, marketValue, costBasis, unrealizedPnl, returnPct, asOfUtc, delayed, freshness, priceSource, holdings[] }`
  - `portfolioRiskFreshness` `{ portfolioId, riskAsOfUtc, isStale, source, freshnessLabel }`

### Verification (Phase 5)

- Backend: `PortfolioValuationTrackerTests` prove debounce (N ticks => 1 broadcast), no per-tick risk recompute, delayed valuation labeling + risk asOf/stale, and tenant-isolated portfolio snapshots; `PortfolioHubTenantIsolationTests` proves cross-tenant subscribe is rejected.
- Frontend: `PortfolioLiveValueCard.test.tsx` proves delayed valuation badge and distinct stale risk-as-of clock render.
- Risk math unchanged; Python risk engine and market-data tests remain green.
