# Phase 4K-Preflight-R1 — Weekend-Sensitive Synthetic Fallback Fix

## Date / scope
**2026-12-12.** Phase 4K-Preflight-R1 only. Fix one reproducible defect blocking Phase4K-Preflight baseline. **No FastAPI decommission.** No route, service, schema, model, migration, test removal, financial-calculation, Python analytics, gRPC, Redis, PostgreSQL, or contract change. No commit / push / merge / pull request.

## Root cause + reproduction evidence

### Exact function + file
- `backend/app/services/market_data_service.py`
- `MarketDataService._generate_synthetic_prices(ticker, lookback_days)`
- Original line called:
```python
end = date.today()
dates = pd.bdate_range(end=end, periods=lookback_days)
```
The generated `pd.Series` receives `len(dates)` synthetic prices. `_generate_synthetic_prices` returns all generated rows; no rows are removed. The test failures were **short input history**, not a formula error.

### Fresh pre-fix reproduction
Command executed in `backend/`:
```text
venv/Scripts/python -m pytest app/tests -q
```
Fresh output:
```text
2 failed, 182 passed, 9 warnings in 26.23s

FAILED app/tests/unit/services/test_market_data_service.py::TestSyntheticFallback::test_generates_full_history_not_a_single_price
  MarketDataService._generate_synthetic_prices("AAPL", lookback_days=100)
  assert len(series) == 100
  E assert 99 == 100

FAILED app/tests/unit/services/test_market_data_service.py::TestSyntheticFallback::test_fetch_from_provider_falls_back_when_enabled
  lookback_days=60
  assert len(result) == 60
  E assert 59 == 60
```
Required baseline at the time: `184 passed, 9 warnings`. Focused `TestSyntheticFallback` before fix: **4 passed / 2 failed** in the original six-test class; after test expansion + fix focused class: **11 passed**. Original test count across full FastAPI suite remains **184** because no test was added or removed.

### Scratch pandas business-day comparison
Same `periods=100`. Raw `pd.bdate_range(end=..., periods=100)` output `raw_len`; adjusted uses `effective_end = BDay(0).rollback(end)`.

```text
Friday    2026-12-11 raw_len=100 effective_end=2026-12-11 adjusted_len=100 first=2026-07-27 last=2026-12-11 no_forward=True
Saturday  2026-12-12 raw_len=99  effective_end=2026-12-11 adjusted_len=100 first=2026-07-27 last=2026-12-11 no_forward=True
Sunday    2026-12-13 raw_len=99  effective_end=2026-12-11 adjusted_len=100 first=2026-07-27 last=2026-12-11 no_forward=True
```
**Confirmed:** pandas `bdate_range(end=..., periods=N)` returns `N-1` when `end` is a non-business day; returns `N` when `end` is a business day.

### Current date
Failure reproduced on **Saturday 2026-12-12**. Baseline had passed on Friday 2026-12-11 in Phase4J; that earlier output was not a Saturday baseline.

## Fix
```python
reference_date = date.today()
# `pd.bdate_range(end=..., periods=...)` returns periods - 1 when
# `end` is a non-business day. Roll back to the most recent business
# day at or before the reference date; never move `end` forward.
end = pd.offsets.BDay(0).rollback(reference_date).date()
dates = pd.bdate_range(end=end, periods=lookback_days)
```
- `BDay(0).rollback(reference_date)` returns `reference_date` when it is a business day; otherwise returns the most recent business day **at or before** it.
- Effective `end <= reference_date`. **No forward-looking rows.**
- `pd.bdate_range` still generates business-day rows only; no weekend/non-business padding; no rows are silently added after `end`.
- Requested `lookback_days` count preserved. `shocks = rng.normal(... size=len(dates))`; `prices = start_price * np.cumprod(1 + shocks)`. The change affects only number + dates of synthetic business-day rows, not values conditional on a given date list + seed.
- Weekday references are unchanged: effective `end == reference_date`, and output equals prior output for prior successful weekday cases.
- `start_price`, `daily_drift`, `daily_vol`, `seed`, RNG construction, series `name`, provenance behavior unchanged.
- No real-market-data provider, cache, `_fetch_from_provider_or_raise`, `_yfinance_download`, `_get_ticker_prices`, `get_prices`, `get_latest_prices`, or production market-data path modified.
- Synthetic provenance remains explicit. No synthetic-data rejection changed. ASP.NET `RejectSyntheticMarketData`, `MarketDataIsSynthetic`, `MarketDataSource`, `MarketDataAsOfReference`, `market_data_is_synthetic` unchanged. Synthetic data still blocks approved risk where required.

## Tests added or adjusted — no test weakened/deleted
**Existing test extended, no net test count change.** `backend/app/tests/unit/services/test_market_data_service.py::TestSyntheticFallback::test_generates_full_history_not_a_single_price`.

Original checks retained:
```python
assert len(series) == 100
assert series.nunique() > 50
```
Original full-length + real day-to-day variation checks now run for multiple references. Added assertions:
- `series.index.is_unique`
- `series.index.is_monotonic_increasing`
- `(series.index.dayofweek < 5).all()`
- `series.index.max().date() <= reference_date`
- repeated call with same frozen reference + same ticker + same requested count returns `series.equals(repeated)`

Reference dates verified:
| Reference | Case |
|---|---|
| `2026-12-11` | weekday |
| `2026-12-12` | Saturday |
| `2026-12-13` | Sunday |
| `2026-12-24` | day before a holiday (Christmas) |
| `2026-12-26` | day after a holiday (Christmas) |

The independent test count remains **184** FastAPI tests; no test was removed, skipped, marked xfail, weakened, or replaced with a lower assertion. Existing `test_deterministic_per_ticker`, `test_different_tickers_get_different_series`, `test_all_prices_positive_and_finite`, `test_fetch_from_provider_falls_back_when_enabled`, `test_fetch_from_provider_raises_when_fallback_disabled`, and all other tests retained. **Source fix, not test assertion fix.**

**Focused output:** `TestSyntheticFallback` **11 passed**.

**Holiday-adjacent scratch output** (frozen `2026-12-24`, `2026-12-25`, `2026-12-26`, `periods=100`; `2026-12-25` itself is Christmas Friday).

**Exact verified output** from actual command:
```text
2026-12-24 Thursday len= 100 first= 2026-08-07 last= 2026-12-24 no_forward= True
2026-12-25 Friday len= 100 first= 2026-08-10 last= 2026-12-25 no_forward= True
2026-12-26 Saturday len= 100 first= 2026-08-10 last= 2026-12-25 no_forward= True
```
This phase verifies holiday-adjacent length/no-forward behavior; it does **not** claim a separate market-holiday calendar. Pandas `BDay`, per requested approach, distinguishes business weekdays vs weekends, not exchange holiday calendar.

## Calendar-day independence proof
Actual scratch output after fix:
```text
2026-12-11 Friday len= 100 first= 2026-07-27 last= 2026-12-11 no_forward= True
2026-12-12 Saturday len= 100 first= 2026-07-27 last= 2026-12-11 no_forward= True
2026-12-13 Sunday len= 100 first= 2026-07-27 last= 2026-12-11 no_forward= True
2026-12-24 Thursday len= 100 first= 2026-08-07 last= 2026-12-24 no_forward= True
2026-12-25 Friday len= 100 first= 2026-08-10 last= 2026-12-25 no_forward= True
2026-12-26 Saturday len= 100 first= 2026-08-10 last= 2026-12-25 no_forward= True
```
- Friday reference `2026-12-11`: `len=100`, `last=2026-12-11`, `no_forward=true`.
- Saturday reference `2026-12-12`: `len=100`, `last=2026-12-11`, `no_forward=true`.
- Sunday reference `2026-12-13`: `len=100`, `last=2026-12-11`, `no_forward=true`.
- Saturday + Sunday effective `end` rolls back to Friday, not forward to Monday.
- Same requested `periods` returns `N`, not `N-1`.

## Analytics drift + seeded reproducibility
**No financial formula changed.** `git diff` for `backend/app/services/market_data_service.py` shows only `end` normalization; no change to `start_price`, `daily_drift`, `daily_vol`, `np.cumprod`, `1 + shocks`, `prices`, `shocks`, `seed`, `rng`, any VaR, CVaR, covariance, volatility, Monte Carlo, Sharpe, Sortino, drawdown, historical, parametric, `monte_carlo`, legacy historical fallback, `CORRELATED_ARITHMETIC_NORMAL_V1`, output schema, or risk calculation.

`git diff` inspection of `backend/app/analytics`, `python-risk-engine`, `contracts/proto/risk/v1/risk.proto`, ASP.NET `RiskApplicationService`, `RiskCalculation`, `SimulationResult`, `RiskMonitoringMetrics`, worker, frontend, schemas/models/migrations shows no Phase4K-Preflight-R1 edits.

**Scratch seeded reproducibility** using `app.analytics.run_simulation`, `random_seed=0`, identical request twice:
```text
seeded_random_seed_0_reproducible= True
explicit_zero_not_treated_as_unseeded= True
```
Check used `num_simulations=100`, `time_horizon=5`, `random_seed=0`, repeated identical call `np.array_equal(a,b)`. `explicit_zero_not_treated_as_unseeded` means seeded `0` output differs from `random_seed=None`, as appropriate. No formula changed. **Synthetic fallback test itself** uses deterministic per ticker + same reference; repeated call `series.equals(repeated)`.

## Fresh execution gates

### FastAPI baseline — PASS
```text
cd backend
venv/Scripts/python -m pytest app/tests -q
→ 184 passed, 9 warnings in 25.77s
```
Matches required `184 passed, 9 warnings`; no test count inflation.

### Python risk engine / gRPC — PASS
```text
cd python-risk-engine
..\backend\venv\Scripts\python.exe -m pytest tests -v
→ 70 passed in 2.88s
```
Contracts + Python analytics unchanged.

### Source restore + `-warnaserror` — PASS
```text
cd src
dotnet restore PortfolioRisk.sln -p:NuGetAudit=false
→ restore succeeds

dotnet build PortfolioRisk.sln --no-restore -warnaserror
→ 0 Warning(s); 0 Error(s)
```
No repo `NU1903` claim. `NuGetAudit=false` used only to avoid known external advisory audit on this verification command; no package/project file changed.

### .NET full test — PASS `189`
```text
cd tests
dotnet test PortfolioRisk.Tests.sln -p:NuGetAudit=false
```
Fresh output per project:
```text
PortfolioRisk.Domain.Tests.dll       9 passed / 0 failed
PortfolioRisk.Application.Tests.dll 60 passed / 0 failed
PortfolioRisk.ContractTests.dll     17 passed / 0 failed
PortfolioRisk.WorkerTests.dll       17 passed / 0 failed
PortfolioRisk.Infrastructure.Tests  34 passed / 0 failed
PortfolioRisk.ArchitectureTests     18 passed / 0 failed
PortfolioRisk.Api.IntegrationTests  34 passed / 0 failed
Total: 189 passed / 0 failed / 0 skipped
```

### Frontend production build — PASS
```text
cd frontend
npm run build
→ production build succeeds
```
`frontend/next-env.d.ts` generated `.next` vs `.next/dev` change was restored; no frontend contract edit.

### Repo hygiene
`git diff --check`.

## Files changed in Phase4K-Preflight-R1
1. `backend/app/services/market_data_service.py` — normalize synthetic `end` to prior business day.
2. `backend/app/tests/unit/services/test_market_data_service.py` — extend existing full-history test across weekday / Saturday / Sunday / holiday-adjacent + no-forward + ordering + repeated determinism; `from datetime import date`.
3. `docs/architecture/phase4k-preflight-r1-synthetic-fallback-fix.md`.

No other Phase4K-Preflight-R1 source changes. Pre-existing uncommitted work, including prior Phase4J `backend/app/main.py` startup warning + accepted docs, left untouched.

## Whether Phase4K-Preflight may re-run
**Yes.** Required FastAPI + Python + .NET + frontend + build baselines are green + this defect is fixed + calendar-day independence + no-analytics-drift + seeded reproducibility verified. **Re-run Phase4K-Preflight Link A/B/C**, especially Link C requires sufficient real `daily_prices`, healthy Compose, authorized user + permissions + membership, portfolio + holdings, `RiskCalculation`, `SimulationResult`, `SimulationJob`, `RiskHistory`, `RiskLimitBreach`, `SimulationCompletedEvent`, `RiskLimitBreachedEvent`, no duplicates + clean DLQ + cross-link value checks.

**Phase4K itself may not proceed** until Phase4K-Preflight passes all links + separate explicit approval for **Phase4K Option 2 retire FastAPI** + confirmation no incident + rollback no longer needed.

## FastAPI + nothing decommissioned
**FastAPI remains present + operational** `backend/`, FastAPI rollback `NEXT_PUBLIC_USE_FASTAPI_ROLLBACK`, `NEXT_PUBLIC_FASTAPI_API_URL`, `POST /api/v1/simulation/run`, `POST /simulation/run`, synchronous compatibility, portfolio/risk/simulation, async ASP.NET routes. **Nothing removed or decommissioned.** No FastAPI route/service/schema/model/migration/test removal. No Python risk-engine removal. No analytics changed. No contracts / keys / DB changed.
