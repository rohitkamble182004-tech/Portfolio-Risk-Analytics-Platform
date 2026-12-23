# Market Data Coverage (M8)

## Current status (launch)

| Data | Provider | Status | Notes |
|---|---|---|---|
| Historical prices / returns | `yfinance` | **Beta fallback (active)** | Used for risk-engine history when Finnhub is not verified. Not a licensed production market-data SLA. |
| Live/delayed quotes | Finnhub (intended) | **NOT VERIFIED / NOT ACTIVE** | No `FINNHUB_API_KEY` configured in this environment. No real candle verification performed. Do not claim Finnhub coverage. |
| News headlines | Configurable (`News:ApiKey`, default provider `finnhub`) | **Not configured by default** | If key unset, `GetRecentNews` returns `status=unavailable`, reason `news feed not configured`. No fabricated headlines/dates. |
| Company fundamentals | None | **Not connected** | `GetCompanyFundamentals` returns `status=unavailable`, reason `Fundamentals feed not connected`. |

## Finnhub verification

- `FINNHUB_API_KEY`: env var name is present in shell but value was empty/unusable at verification time.
- Quote check (AAPL, literal token): `HTTP_STATUS=401`, body `{"error":"Please use an API key."}` (2026-12-22 verification run).
- Candle check: **NOT PERFORMED** (quote/key validation failed; no usable key).
- Result: **UNVERIFIED**. Quotes/history remain on yfinance beta fallback. Finnhub must not be described as active/verified.

### To verify Finnhub (when key is available)
1. Set `FINNHUB_API_KEY` (env only; never commit).
2. Request one real candle endpoint and confirm HTTP 200 + valid candle payload.
3. Record raw response metadata (symbol, resolution, count, status) in this file.
4. Switch quote path to Finnhub; keep yfinance as history fallback only until a licensed feed replaces it.

## Data-source disclosure rule

- Every risk view and AI answer must show the underlying source.
- Delayed/EOD data must carry a **"delayed/EOD, not live"** badge/notice.
- AI answers/reports are grounded to tool output only; unavailable data is shown as unavailable.

## Launch blockers (must resolve before production launch)

1. **Replace yfinance beta fallback** with a licensed/contracted market-data provider for history and quotes (SLA, terms, redistribution rights confirmed).
2. **Finnhub key verification**: configure key, verify real candle 200 response, record evidence; only then mark Finnhub active.
3. **News provider key/config**: configure and verify licensed news source if market_analyst is enabled for users.
4. **Fundamentals feed**: connect licensed fundamentals source or keep feature explicitly unavailable (no fabricated figures).
5. **Free-tier AI guard**: keep `Ai:*:FreeTier=true` until paid/no-training deployment is approved; real portfolio data must remain blocked under free tier.
6. **Legal/compliance review**: confirm data redistribution/display rights for all providers before public launch.

## AI provider status (2026-12-23)

| Provider | Model (configured default) | Key status | Live status | Notes |
|---|---|---|---|---|
| Groq (light tasks) | `openai/gpt-oss-120b` | Valid (direct `/openai/v1/models` => 200) | **VERIFIED (light task, live)** | Live `/api/v1/ai/ask` (dataScope=`synthetic`, question "any recent news for AAPL?") => HTTP 200, agent=`market_analyst` (Light), provider=`groq`, model=`openai/gpt-oss-120b`, grounded response (no fabricated news; "news feed not configured"). Previous retired default model returned 404 `model_not_found` for this key; replaced with available `openai/gpt-oss-120b`. |
| Gemini (complex tasks) | `gemini-2.5-flash` | UNVERIFIED (no valid AIza key with confirmed access) | **UNVERIFIED** | Complex tasks fail explicitly when Gemini unavailable; no silent fallback to Groq (confirmed: "what are my biggest risks?" => HTTP 502 + log "AI provider gemini failed for complex task; no silent fallback allowed"). |
