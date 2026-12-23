# Launch Readiness (M8 closeout)

Date: 2026-12-23  
Branch: `feature/m8-feeds` (HEAD at closeout: see git log)

## Engineering status (live-verified)

All engineering paths are live-verified (env-only keys, no secrets in repo):

- Risk engine: Python gRPC engine + .NET `/api/v1/risk/advanced` return real metrics (VaR/CVaR/etc.) from real price series; no AI computes risk.
- Candle/history: pluggable provider router (`Data:History:Provider`) with quality gate (degraded/flat/duplicate/insufficient series rejected; router falls back). Twelve Data live-verified (`source=twelvedata`, delayedFlag=true). Stored yfinance path guarded by quality/availability gate.
- AI: complex tasks route to Gemini only (no silent Groq fallback); light tasks route to Groq. Gemini complex `/api/v1/ai/ask` live-verified (grounded, tool-cited). Groq light `/api/v1/ai/ask` live-verified (grounded, no fabricated news). AI failure does not block portfolio/risk.
- Finnhub quote: live-verified (HTTP 200). Finnhub free candle endpoint is premium (403) — handled as `PremiumRequired` fallback, not a crash.
- Report: `/api/v1/ai/report` returns grounded markdown report (live-verified).
- Wiring script: `scripts/verify-wiring.ps1` / `.sh` parameterized for Gemini/Groq/Finnhub/TwelveData/DB/HistoryProvider with PASS/FAIL/UNVERIFIED semantics.
- Gates: build 0/0; Application 60/60; Infrastructure 90/90; Contract 20/20; Python 86 passed; frontend 0 failed.

## Non-code gates (must resolve before paid/public launch)

These are contracts/plans/legal decisions, not code defects:

1. **Market data licensing (history/candles)**
   - `yfinance` is an unofficial/beta source and is **not licensed for paid redistribution**. Keep for dev/beta only.
   - Twelve Data free tier is rate/credit-limited; **review Twelve Data terms before commercial/paid use**.
   - Recommendation: contract a licensed history/candle provider (SLA, redistribution rights) for production; configure via `Data:History:Provider`.

2. **AI provider plans / data handling**
   - Gemini/Groq were verified on free-tier keys. **Move to paid/no-training plans** (and confirm data-processing terms) before real customer portfolios.
   - Free-tier guard remains ON (`Ai:*:FreeTier=true` blocks real portfolio data unless `synthetic|dev|demo`). Do not disable for real data until paid/no-training is confirmed.
   - Complex->Gemini-only routing is preserved; do not silently route complex tasks to Groq.

3. **Finnhub candles**
   - Finnhub `/stock/candle` is **paid/premium** (403 on free plan). Quotes/news work on free tier. Only enable candles (`Finnhub:CandlesEnabled=true`) with a paid plan verified by 200 response.

4. **Data disclosure / compliance**
   - Every risk/AI response must show actual data source and delayed/EOD status (already implemented). Confirm legal/compliance review for displayed/redistributed data.

5. **Operational**
   - Rotate any keys that were shared in chat/logs. Store secrets in env/secret manager only.
   - Run full wiring script with all 5 keys (including Groq) in a clean env and confirm 12/12 PASS before release.

## Explicit statement

Engineering paths are live-verified. Remaining work is licensing, provider-plan, and legal/compliance decisions — not code.