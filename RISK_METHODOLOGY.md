# Risk Methodology (M4)

## Scope / authority
- The Python risk engine (`python-risk-engine/app/quant/`) is the **authoritative calculator**.
- No risk math is implemented in .NET or in the AI layer. .NET/gRPC only transport validated inputs and return traceable results.
- Legacy Phase-2 analytics (`backend/app/analytics/*`, wrapped by `python-risk-engine/app/adapters/legacy_analytics_adapter.py`) remain unchanged for backward compatibility.

## Data source decision (recorded)
- **Finnhub quote verification:** VERIFIED (2026-12-23). `/quote?symbol=AAPL` returned HTTP 200 with numeric `c` price using a valid key (env-only). Finnhub free tier supports `/quote` (and news).
- **Finnhub candle history:** **NOT VIABLE on Finnhub free tier** — `/stock/candle` returned HTTP 403 `You don't have access to this resource.` (2026-12-23, free plan). M3 capability-registry metadata that implied free candle support is superseded by this live plan constraint.
- **Decision applied (conservative):** history/candles = `yfinance` (beta fallback, already wired) until a licensed candle feed or paid Finnhub plan is configured and verified (200). Quotes = Finnhub when a valid key is verified (200), otherwise fallback labeled `yfinance (beta)` / unavailable.
- **Fallback:** yfinance for historical prices; synthetic data is never used for approved calculations (fail closed per existing guard). Every metric/response must carry the actual `data_source` used (never a blanket "finnhub").
- **Provenance:** every metric result carries `data_source`, `data_window_start/end`, `frequency`, `currency`, `annualization`, and `inputs_hash`.

## Input contract (price series)
Each instrument input declares:
- `symbol`, `currency` (ISO-4217), `asset_class`, `frequency` (daily default), `adjustment_type` (`NONE|SPLIT|DIVIDEND|TOTAL_RETURN`), `timestamps` (ISO-8601 asOf, oldest->newest), `prices` (original currency), optional `fx_to_base` (base-currency units per 1 quoted-currency unit, aligned to timestamps), optional `detail` map.

Request-level inputs: `portfolio_id`, `window` (label), `frequency`, `confidence`, `benchmark`, `base_currency`, `risk_free_rate` (annualized), `horizon_days`, `missing_data_policy` (`REJECT` default | `DROP` | `FORWARD_FILL`), `monte_carlo_seed`, `monte_carlo_paths`, `data_source`.

## Data hygiene (explicit)
- **Ordering:** timestamps sorted ascending; duplicate timestamps deduped keeping the last observation (warning emitted).
- **NaNs:** leading NaNs dropped with warning; interior NaNs rejected under `REJECT` (default). `DROP`/`FORWARD_FILL` may remove/fill per policy; fill never invents prices beyond forward fill.
- **Gaps:** calendar gaps counted and warned (tolerance 4 days for daily, to cover weekends/holidays); gaps are not interpolated.
- **Zero/negative prices:** rejected (`QuantValidationError`).
- **Infinite/non-finite:** rejected.
- **FX alignment:** when instrument currency != base currency, `fx_to_base` must be supplied, aligned by timestamp, positive and finite. Base price = `price * fx_to_base`. Original currency is never overwritten.
- **Minimum observations:** returns require >= 2 price points; annualized metrics warn when < 30 return observations.

## Metrics (formulas / assumptions)
All returns are fractions (not %). Annualization uses 252 trading days for daily frequency (`sqrt(252)` for volatility, `*252` for mean return scaling).

| Metric | Formula | Assumptions / edge cases |
|---|---|---|
| Simple return | `r_t = P_t / P_{t-1} - 1` | Positive prices; oldest->newest. |
| Log return | `l_t = ln(P_t / P_{t-1})` | Continuous compounding; positive prices. |
| Annualized return | `mean(r) * 252` | Arithmetic scaling; warns if <30 observations. |
| Volatility (daily) | `std(r, ddof=1)` | Sample std. |
| Volatility (annualized) | `std(r, ddof=1) * sqrt(252)` | i.i.d. sqrt-time scaling. |
| Beta | `Cov(a,b) / Var(b)` | OLS vs benchmark; zero benchmark variance => insufficient data. |
| Alpha | `(mean(a)-rf_d - beta*(mean(b)-rf_d)) * 252` | CAPM, annualized. |
| Sharpe | `(mean(r)-rf_d)*252 / (std(r)*sqrt(252))` | rf annualized input; zero vol => unavailable. |
| Sortino | `(mean(r)-rf_d)*252 / (downside_dev*sqrt(252))` | Downside dev over returns below MAR (0) with ddof=0; no downside => unavailable. |
| Treynor | `(ann_return - rf) / beta` | beta zero => unavailable. |
| Max drawdown | `min(wealth/peak - 1)` | Wealth compounds `(1+r)`; reported negative. |
| Max drawdown duration | periods from peak to trough | integer periods. |
| Historical VaR | `-percentile(r, (1-confidence)*100) * sqrt(h)` | Empirical; positive loss magnitude. |
| Parametric VaR | `-(mu*h + z_{1-c}*sigma*sqrt(h))` | Normal distribution (variance-covariance). |
| Monte Carlo VaR | percentile of simulated compounded horizon returns | Arithmetic-normal shocks calibrated to sample mean/std; seed-controlled. |
| Historical CVaR | `-mean(r <= VaR_threshold) * sqrt(h)` | Expected shortfall; fallback to VaR if empty tail. |
| Parametric CVaR | `sigma*sqrt(h)*phi(z_alpha)/alpha - mu*h` | Normal ES. |
| Monte Carlo CVaR | mean of simulated tail losses | Same simulation as MC VaR. |
| Correlation / covariance | Pearson / sample covariance (`ddof=1`) | Requires >=2 observations. |
| Concentration (HHI) | `sum(w_i^2)` (normalized abs weights) | Range (1/N,1]. |
| Top-N weight | sum of largest N normalized abs weights | Default N=3. |
| Diversification ratio | `(w'*sigma_i) / sqrt(w'*Cov*w)` | Higher = more diversification. |
| Tracking error | `std(r_p-r_b, ddof=1)*sqrt(252)` | Active return volatility. |
| Information ratio | `ann(mean(active)) / tracking_error` | Zero TE => unavailable. |
| Component VaR | `w_i * z * (Cov*w)_i / sigma_p` | Parametric normal; marginal/component contributions. |

## Asset-class handling
| Asset class | Handling | Unavailable when |
|---|---|---|
| Equity | annualized vol, max drawdown; beta/alpha via benchmark | no benchmark for beta at portfolio level |
| ETF | tracking error vs benchmark; overlap flag | benchmark missing / overlap data missing |
| Bond | duration, modified duration, convexity | any BondDetail field missing (never fabricated) |
| Crypto | annualized vol, tail ratio p95/p50, excess kurtosis; fat-tail note | median abs return zero for tail ratio |
| Forex | annualized FX volatility, exposure decomposition note | - |
| Commodity | annualized vol, roll-risk note | roll risk unavailable without futures curve |
| REIT | equity-style vol/drawdown + rate-sensitivity note | rate factor series missing |

## Traceability
Every metric returns: `name`, `value` (or unavailable), `method`, `unit`, `inputs_hash` (SHA-256 of canonical inputs), `data_window_start/end`, `frequency`, `confidence` (where applicable), `currency`, `annualization`, `data_source`, `status`, `reason`, `asset_class`, `symbol`.

## gRPC
- New additive RPC: `RiskEngineService.CalculateAdvancedRisk(AdvancedRiskRequest) -> (AdvancedRiskResponse)`.
- Existing RPCs unchanged (field numbers unchanged; backward-compatible).
- Errors: invalid input => `INVALID_ARGUMENT`; insufficient observations => `FAILED_PRECONDITION`; deadline respected by server/caller.

## Known limitations
- Monte Carlo uses arithmetic-normal shocks (not lognormal GBM) for the M4 quant path; documented in method name/metadata.
- Annualized metrics are low-confidence below 30 observations (warning emitted).
- No live market-data fetch inside the engine; inputs are supplied by caller.
- FX conversion assumes aligned observed rates (no interpolation). 
