# Market Data Service (Phase 1)

Provider abstraction + historical OHLCV. **No live streaming yet** (`streaming=false`).
Phase 2 will address streaming, including Finnhub's **one-connection limit per
API key**: the backend must hold a single shared WebSocket connection with
broker fan-out rather than opening per-user or per-request sockets. All returned
quotes/candles are explicitly marked `delayed=true`; never label delayed or EOD
data as live.

## Run

```bash
uvicorn app.main:app --host 127.0.0.1 --port 8001
```

Environment-only configuration (never commit secrets):

| Variable | Purpose |
|---|---|
| `FINNHUB_API_KEY` | Finnhub `/quote` (free-tier verified) and `/search` |
| `FINNHUB_BASE_URL` | Default `https://finnhub.io/api/v1` |
| `FINNHUB_CANDLES_ENABLED` | `true` only with a paid Finnhub candle plan; default `false` |
| `TWELVEDATA_API_KEY` (or `Data__TwelveData__ApiKey`) | TwelveData `/time_series` |
| `TWELVEDATA_BASE_URL` | Default `https://api.twelvedata.com` |
| `MARKET_DATA_HISTORY_PROVIDER` | `twelvedata`, `finnhub` or `yahoo-research` |
| `MARKET_DATA_HISTORY_FALLBACK` | Comma-separated fallback order; default `yahoo-research` |

## ProviderAdapter protocol

`app.adapters.base.ProviderAdapter` defines:

- `get_history(symbol, interval, start, end) -> list[Candle]`
- `get_quote(symbol) -> Quote`

`Candle = {t, o, h, l, c, v}` with `t` UTC-normalized ISO-8601 (`...Z`).
Canonical intervals: `1m, 5m, 15m, 30m, 1h, 4h, 1w, 1d`. Unsupported intervals
return an explicit error instead of silent substitution.

| Adapter | Source tag | Coverage | Notes |
|---|---|---|---|
| `finnhub.py` | `finnhub` | `/quote`, `/search` live-verified on free tier; `/stock/candle` premium | HTTP 403 on candles maps to `PremiumRequired`; quotes explicitly `delayed=True` |
| `twelvedata.py` | `twelvedata` | All 8 canonical intervals, daily + intraday OHLCV | Env-only key; free tier quota/rate-limited; review license terms before paid redistribution |
| `yahoo.py` | `yahoo-research` | Research/backfill only | Unofficial interface; **not licensed for paid redistribution**; `get_quote` returns `unavailable` (`research_only_no_quote`) |

## Quality gate

`app.quality.evaluate_quality` mirrors the existing C# `CandleSeriesQuality.Evaluate`
(thresholds: `>=20` bars, duplicate timestamp ratio `<=5%`, positive closes,
zero-return ratio `<=80%`, return std `>=1e-5`). Degraded/insufficient series are
**never returned as `ok`**; the response carries `status="insufficient_data"`,
`candles=[]`, `quality.reason` and per-provider `attempts`.

## Endpoints

- `GET /health`
- `GET /providers` (health + supported intervals per provider)
- `GET /symbols?q=...` (Finnhub `/search`)
- `GET /quote/{symbol}` (Finnhub)
- `GET /history/{symbol}?interval=1d&range=1y` (`range` in `1d,1w,1m,3m,6m,1y,5y`, or explicit `start`/`end`; optional `provider=` disables fallback)

ASP.NET proxy (`src/PortfolioRisk.Api`, `[Authorize]`, tenant-scoped via
`X-Organization-Id` header; no bearer or provider keys forwarded):
`GET /api/market/symbols?q=`, `GET /api/market/quote/{symbol}`,
`GET /api/market/history/{symbol}?interval=1d&range=1y`,
`GET /api/market/providers`. Configure with `MarketDataService:BaseUrl` or
`MARKET_DATA_SERVICE_URL` (default `http://127.0.0.1:8001`). The API re-applies
`CandleSeriesQuality.Evaluate` (timestamp-preserving overload for intraday bars)
as defense in depth: degraded series return `422 insufficient_data` with
`candles=[]`, upstream premium/rate-limit/unavailable returns `503` with an
explicit status.

Tests: `pytest -q tests` from this directory.
