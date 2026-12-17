# Financial Correctness Review

**Phase 0 review. No calculation behavior was changed.** Every statement below is backed by reading `backend/app/analytics/*`, `backend/app/services/*`, `backend/app/utils/*`, `backend/app/schemas/*`, `backend/app/api/v1/*`, `frontend/*`, running baseline tests, capturing baseline outputs on deterministic synthetic data, and **numeric probes** (short Python checks against current functions; outputs quoted). Verdicts: **OK**, **GAP** (not handled / can't tell), **ISSUE** (likely incorrect vs docstring / convention / requirement), **DOC-ISSUE** (ambiguous documentation). Any change requires documented issue + golden test of current output + explicit versioned change (see `migration-plan.md`).

**Baseline regression capture.** Phase 0 generated golden outputs on deterministic data (seeded synthetic 3-asset log-return prices `n=120`, `w=[0.5,0.3,0.2]`, known `μ`,`Σ`, `portfolio_value=100_000`, `confidence∈{0.95,0.99}`, `time_horizon∈{1,5,10}`, `num_simulations=1000`, `time_horizon=30`, `random_seed=42`, plus simple known vectors). **Checked into repo:** `backend/app/tests/golden/fixtures/risk_golden_baseline.json` + `backend/app/tests/golden/test_risk_golden_regression.py`, covering returns, volatility, covariance/correlation, Cholesky, historical/parametric/simulation VaR + CVaR, Monte Carlo, `sample_paths`, `simulation_summary`, `_sharpe`, `_sortino`, `_max_drawdown`, `cagr`, `rolling`, `Parkinson`, `ledoit_wolf`, `EWMA`, `var/cvar_from_simulations`. **`venv/Scripts/python -m pytest app/tests/golden -q` → 29 passed; full suite → 184 passed.** Phase-0 numeric probes verified `historical_var` negative outputs, `parametric_cvar` `abs()`, `annualized_return` log-return mismatch, `_max_drawdown` log-return mismatch, cache key omissions, `monte_carlo` misroute. 

**Sign conventions (currently implemented).** VaR/CVaR = **positive loss magnitude** (claimed in docstrings); `var_pct`,`cvar_pct` fractions; `var_dollar`,`cvar_dollar` currency. **But outputs are not clamped at zero.** `max_drawdown` negative fraction. `annualized_return`,`historical_volatility`,`sharpe`,`sortino`; `PortfolioService.return_pct`,`gain_loss_pct` percent vs risk fractions. 

---

## Required checklist

### 1. Historical VaR vs Parametric VaR vs Monte Carlo VaR

**Historical VaR** `historical_var`: empirical `np.percentile(daily_returns, (1-confidence)*100)`, negated; `var_pct`; `sqrt(time_horizon)`. Uses `lookback_days` history. **No minimum sample size; no `n≥1/(1-confidence)`; no tail observation check; no confidence check inside fn; `np.percentile` linear interpolation; output can be negative; sqrt-time scaling.** `RiskRequest` `confidence_level`, `time_horizon`, `portfolio_value`, `lookback_days`. 
**Parametric VaR** `parametric_var`: variance-covariance; normality; `μ_d`,`Σ_d`,`w`,`T`,`portfolio_value`; `μ_p T - Φ⁻¹(1-c)...` as implemented `-(μ_p T + z σ_p sqrt(T))` where `z=Φ⁻¹(1-c)`; `port_variance=(w'Σw)T`. `RiskService` uses `mean=μ_log`, `Σ=EWMA(log returns)`. **No clamp; no PD check; no normality test; no `σ²/2`.** 
**Monte Carlo VaR**: **Not wired** into `/api/v1/risk/metrics`. `RiskMethod.monte_carlo` returns historical output labeled `monte_carlo`. `/risk/methods` advertises it. `var_from_simulations` exists but unused. **Separate `/simulation/run`** computes **horizon** VaR from simulated final-value return distribution, not `RiskMetrics`. `simulation_summary`. 
**Currently correct?** Historical & parametric mechanically match commonly stated formulas *only if* returns are simple iid normal daily with no drift issues; **currently fed log returns**; **no clamping**; horizon scaling approximations. **Confidence validation** `[0.90,1.0)`; **95/99 accepted**; confidence `0.95`,`0.99`. 
**Verdict: ISSUE + DOC-ISSUE.** Requirement says "Parametric VaR, if present"; present; **`monte_carlo` advertised but not Monte Carlo VaR.** 

### 2. Confidence levels 95% and 99%

- `confidence_level` `0.95`,`0.99`. `alpha=0.05`,`0.01`. 
- Historical 95%: `np.percentile(returns,5)`, negated, `√horizon`. Historical 99%: `np.percentile(returns,1)`. 
- Parametric 95%: `z=Φ⁻¹(0.95)=+1.6449`; `z_loss=Φ⁻¹(1-c)=-1.6449`. `var=-(μ+z_loss σ)`. 
- `confidence_level` bound `[0.90,1.0)`; rejects `0.5`, accepts `0.90`,`0.95`,`0.99`, rejects `1.0`,`0.899`. `ge=0.90`. 
- **No test that 99% ≥ 95% on historical (with no clamp, still usually holds); `test_95_exceeds_90`, `test_99_exceeds_95` for `var_from_simulations`, not `historical_var`. No exact `0.95`/`0.99` numeric vector.** 
- `RiskRequest.confidence_level`, `SimulationRequest.confidence_level`. `simulation_summary`. **Verdict OK mechanics; GAP testing.** 

### 3. CVaR / Expected Shortfall tail definition

**Historical** `threshold=np.percentile(returns,alpha*100)`; `tail=returns[returns <= threshold]`; `cvar=-tail.mean()*sqrt(T)`. **Tail includes equality `<=`.** Threshold percentile matches VaR percentile. But because `np.percentile` interpolates, observed count below `threshold` can be `< n*alpha`; `tail` includes interpolated threshold value; no minimum count; `cvar_pct >= var_pct` not enforced but usually holds on empirical data if `var=-threshold`. **CVaR scaling `sqrt(T)`** (approximation; exact horizon ES requires horizon returns / model). No clamp. Empty→0. 
**Parametric normal ES** `ES = -μ + σ φ(Φ⁻¹(α))/α`; implemented; **then `abs(...)`.** Correct normal ES formula otherwise, but `abs` converts negative ES into positive loss, inconsistent with historical + no `CVaR≥VaR`. **Docstring says `ES=-μ + σφ(z)/(1-α); z=Φ⁻¹(1-α)` in comment, but implementation uses `z=Φ⁻¹(α); pdf(z); /α`.** The implementation formula is the correct normal left-tail expression; comment's `1-α` name is misleading. 
**`cvar_from_simulations`**: `threshold`, `tail <= threshold`, `-tail.mean`; no `sqrt`; no clamp; **must receive over-horizon returns**. 
**`simulation_summary`**: `var_threshold=np.percentile(pct_returns,alpha*100)`; `tail=pct_returns[pct_returns <= threshold]`; `cvar_dollar=-tail.mean()*initial_value`; `var_dollar=-var_threshold*initial_value`; `cvar_dollar>=var_dollar` usually; no clamp; `cvar_dollar`. 
**Verdict: ISSUE** (`parametric_cvar abs()`, no clamp; historical negative outputs) + DOC-ISSUE (comment formula names). 

### 4. Return construction: simple vs logarithmic returns

- **`log_returns`** used by `RiskService`, `SimulationService`, `portfolio_service`? Portfolio `_to_out` no returns; **`get_portfolio_analytics` uses `simple_returns`-equivalent**; market risk uses **log returns**. 
- **Historical VaR** `historical_var` docstring says period returns; currently receives **log returns**; VaR on log return vs loss on simple P&L approximation. **Parametric** assumes normality; currently log-normal if source prices GBM but `parametric_var` called on log returns with normal model, not log-normal price transformation. **Monte Carlo** uses `mean_ret`,`Σ` from **log returns** but `daily_asset_returns` are **normally distributed, arithmetically compounded** returns, not `exp(N(...))-1` log-normal returns. **Docstring says GBM but not implemented.** 
- **`annualized_return`** expects *simple* returns (`(1+r_t)`); **`RiskService` passes log returns.** Numeric probe on deterministic log-return series gave `annualized_return=0.3757` whereas correct `exp(mean(log_r)*252)-1 = 0.3919`. 
- **`_max_drawdown`** uses `(1+returns).cumprod()`; on log returns correct wealth is `exp(returns.cumsum())`. Baseline log-return probe miscomputes. 
- **`_sortino`,`_sharpe`** inherit `annualized_return` on log returns; downside deviation computed on log returns. 
- **`PortfolioService.get_portfolio_analytics`** uses simple returns but **pooled per asset**, not weighted portfolio. 
- **`simple_returns`** doesn't scrub `inf`; **`log_returns`** does. **`.dropna()`** complete-case; no `pct_change`+`drop inf`. 
- **Verdict: ISSUE.** Formula change requires versioned correction; preserve legacy outputs in `calculation_version=legacy`. 

### 5. Return frequency: daily, monthly, annual

- **Implemented: daily only** (`TRADING_DAYS_PER_YEAR=252`; `RISK_FREE_DAILY=0.05/252`; `MarketDataService` daily adjusted close; `historical_var` `time_horizon` in trading days; `SimulationRequest` trading days; `time_horizon` `[1,1260]`; `lookback_days` calendar-adjusted `*1.5` to fetch; `pd.bdate_range` synthetic). 
- **`annualized_return`,`historical_volatility`,`ewma`,`portfolio_volatility`,`_sharpe`,`_sortino` `periods_per_year=252`.** No monthly/annual `periods_per_year` wiring at API; `time_horizon` in VaR means holding period in days not return frequency; `horizon` in `run_simulation`. 
- **Not supported:** monthly returns; annual returns; calendar-day annualization `365`; business-day vs calendar-day; `periods_per_year=12`; `252` configurability; exchange holiday calendar complete. `app/utils/date_utils` holidays only 2024-2025; `pd.bdate_range`. 
- **Verdict GAP**; document currently only daily. 

### 6. Annualization convention

- Vol `σ_d * sqrt(252)`. Return `((1+r_total)^(252/n)-1)` assuming simple daily; **currently called on log returns.** 
- VaR/CVaR horizon `*sqrt(T_days)`. Parametric `μ·T`, `Σ·T`. Monte Carlo runs `T` daily steps; annualized metrics not relevant. `SimulationSummary`. 
- `PortfolioService.get_portfolio_analytics` `np.mean(returns)*252`, `np.std(returns)*sqrt(252)`, **population std `ddof=0`**, **pooled asset returns**. `historical_volatility` uses `ddof=1`. 
- `EWMA` `sqrt(λ...); annualized`. 
- `Sharpe=(ann_return - rf_annual)/ann_vol`. `Sortino=(ann_return-rf_annual)/downside_std_annualized`. 
- `Sortino` downside deviation uses `.std(ddof=1)*sqrt(252)` on negative-only returns instead of `sqrt(mean(min(r - target,0)^2)*252)`. 
- **Verdict ISSUE + DOC-ISSUE.** 

### 7. Sample vs population volatility

- `historical_volatility`: `pd.Series.std()` **sample `ddof=1`.** 
- `sample_covariance`: pandas `.cov()` **`ddof=1`.** 
- `PortfolioService.get_portfolio_analytics`: `np.std` **`ddof=0`.** 
- `EWMA`: weighted population-style variance; **not** sample-adjusted; `weights` sum 1. 
- `simulation`: empirical sample covariance `ddof=1`. `sample_paths`. 
- `simple_returns`/`log_returns`. 
- **Verdict ISSUE** (inconsistency between `/risk/metrics` volatility + `get_portfolio_analytics` volatility + `historical_volatility` vs `PortfolioService`); document; don't silently harmonize. 

### 8. Sharpe ratio numerator and risk-free-rate alignment

- **Hardcoded `risk_free_annual=0.05`,** `RISK_FREE_DAILY=0.05/252`; not configurable per request; not inflation; not tenant; not currency. 
- `ann_return=annualized_return(port_returns)`; **miscomputed because `port_returns` are log returns.** `ann_vol=historical_volatility(port_returns)`. **Numerator `ann_return - risk_free_annual`, denominator `ann_vol`.** 
- RF aligned *annually* on both sides as implemented, but return construction inconsistent; no daily RF for daily Sharpe; no `RF` periodicity check; no `RF` subtraction inside periodic returns before volatility (standard Sharpe uses excess returns; here volatility uses raw returns, numerator uses total - RF; common simplification but should document). 
- Rounded `round(...,4)`. `None` if `ann_vol==0`. No clamp. 
- **`get_portfolio_analytics`** separately uses `rf=0.05`, `annual_return = mean(pooled)*252`, `volatility=pooled_std*sqrt(252)`. 
- **Verdict ISSUE + DOC-ISSUE.** 

### 9. Sortino ratio numerator and downside-deviation target/MAR

- **Target/MAR currently `0`** for selecting `port_returns < 0`. **Risk-free rate used in numerator (`RF_annual`), not as MAR in denominator.** No `minimum_acceptable_return`. 
- `downside_std = std(returns[returns<0]) * sqrt(252)`, `pandas ddof=1`, **subtracts the mean of negative returns** rather than `mean(min(r - MAR,0)^2 over all r)`. `Sortino = (ann_return - RF) / downside_std`. 
- Correct Sortino `Sortino = (mean(r) - MAR)/sqrt(mean(min(r-MAR,0)^2))` or `(ann_return - MAR_annual)/downside_deviation_annual`, **MAR aligned**. Many conventions; repo has none. `downside==[]→None`. `downside_std==0→None`. `ann_return`. 
- **Verdict ISSUE + DOC-ISSUE.** 

### 10. Maximum drawdown based on cumulative wealth

- `_max_drawdown` `cum=(1 + returns).cumprod(); peak=cum.cummax(); dd=(cum-peak)/peak; min`. **Requirement says drawdown on cumulative wealth;** currently **inputs are log returns**, but `1+log_r` is not wealth. Correct `wealth=exp(returns.cumsum())`. `cumulative_returns` uses `(1+r).cumprod()`, which assumes simple returns. 
- **Does not prepend initial wealth.** `cum[0]=1+r_1`, `peak[0]=cum[0]`, not `1`; **a first-period loss is not measured** (probe `[-0.1,-0.05,0.02]`→`-0.05`, correct simple-returns value with initial `1`→`-0.1`; currently inputs are log returns). Correct on log returns: `wealth=exp(concat(0, returns).cumsum()); peak=wealth.cummax()`. **Initial scale** `1`, not `portfolio_value`, but scale cancels. No `max(0,...)`. No recovery; no duration; no underwater. `empty→None`. `nan/inf→None` applies when `.min()` result itself is NaN/Inf; NaN at individual elements may be skipped by pandas `.min()`. 
- `get_portfolio_analytics` no drawdown. Frontend displays `abs`. 
- **Verdict ISSUE.** 

### 11. Covariance matrix symmetry and missing-data alignment

- `sample_covariance` uses pandas `.cov()`; **symmetric**; output `nan→0`; `len<2→zeros`. **But `log_returns` `.dropna(how="any")` first removes days where any asset has NaN; complete-case.** No per-pair alignment; no `min_periods`; no reindex across tickers; `MarketDataService` `.dropna(how="all")`. Asset starts/ends misaligned reduce or shift observations. 
- **`_align_weights`** re-normalizes over tickers with data after `log_returns`; **missing assets silently removed; weights renormalized** (see §12). 
- **`sample_covariance` doesn't scrub inf in input before pandas `.cov()`;** `log_returns` scrubs its own output. 
- **`cholesky_decompose`** symmetrizes `(C+C.T)/2`, `nan→0`, `inf→0`. 
- `ewma_covariance` symmetric if inputs complete; **centered by unweighted total mean**; `nan_to_num`. 
- **Missing dates** exchange holidays; per-ticker `.dropna`; `pd.DataFrame`. No `ffill`; no `max_staleness`. 
- **Verdict ISSUE + GAP.** 

### 12. Correlation stability and covariance regularization

- `correlation_from_covariance`: `std=sqrt(diag); corr=Σ/(std outer std); 0 if denominator≤0; diag=1`. **No `nan` scrub; no symmetrize; no eigenvalue check; no clamp `[-1,1]`** (correct inputs naturally in range; numeric drift possible); output can contain NaN if `std` NaN; baseline sanitize at service boundary would scrub. 
- `cholesky_decompose` tries `ridge=1e-8`, ×100 until `1.0`, on `scipy.linalg.LinAlgError`; `ValueError` after. **Regularization silently changes Σ**; no warning emitted to API; comment says "fail loudly" for `max_ridge`, but retries within silently; no `warnings`. 
- **Monte Carlo uses ridge-regularized `L`, while `parametric_var`,`parametric_cvar` use raw Σ**; results can differ on non-PD covariance. `sample_covariance` can return non-PD due to short history / collinearity; `nan→0`; no Ledoit-Wolf wired. 
- `ledoit_wolf_covariance` optional + unused; no `sklearn` requirement. `correlation` output. 
- **Verdict ISSUE + GAP.** 

### 13. Weight normalization

- `_align_weights(requested, weights, found)`: `w = [requested_weights.get(t,0) for t in found]`; `w/sum`. `sum` can be `0`→ValueError; `sum<0` would normalize negative; no NaN check; **`found` tickers that failed are dropped and remaining weights renormalized to 1.** `found` order from `prices.columns`. **If `w.sum()` originally `1`, after dropping a ticker it renormalizes;** **if duplicate tickers, dict `zip` keeps last,** while `len(requested)==len(weights)` check doesn't reject duplicates. 
- `portfolio_returns` checks `Σw=1±1e-4`, not non-negative. 
- `normalize_weights` `w/sum`, `sum<=0` error, no NaN. 
- **Frontend `riskApi.getMetrics`** filters positive finite, renormalizes among kept, uppercases; **filters `tickers` independently by `params.weights[i]>0`, then slices `weights` `0..len(validTickers)-1`, which can misalign.** **`useRiskMetrics`** already normalizes. **Portfolio `_to_out`** recalculates market-value weights; `Holding.weight`. 
- **Simulation `_align_weights`** same as risk. 
- **Weights for `RiskRequest` not required to sum to 1; server renormalizes**; **no shorts/leverage preservation.** 
- **Verdict ISSUE + DOC-ISSUE.** 

### 14. Short positions

- **Holding** `quantity` `gt=0`, `avg_cost` `gt=0`; no negative shares; no short proceeds; no borrow; no negative `value`. 
- `RiskRequest.weights` has no `ge=0`; service can accept negative weights if Σw>0; `portfolio_returns` checks Σ only; `historical_var`,`parametric_var`,MC would calculate *if* called, but `_align_weights` renormalization preserves negative weights if total positive. But holdings can't feed shorts; no `PositionSide`. 
- `HoldingIn.asset_class`; `PortfolioIn`. No options. No derivatives. **Frontend `AssetClass` no short.** 
- **Verdict GAP** (explicitly document; target must clarify shorts before implementing; preserve current no-short for portfolio API). 

### 15. Leverage

- **No leverage field; no gross/net exposure checks;** `RiskRequest` weights can sum >1 **but `_align_weights` normalizes Σw→1!** Server can't receive un-normalized leverage through `RiskRequest` because service renormalizes; `portfolio_returns` direct calls could accept Σw≠1 only after check Σw=1... it rejects. **No margin; no borrow; no `leverage`; no `net_exposure`,`gross_exposure`.** 
- `RiskService` normalizes weights to Σ=1, **silently destroying leverage**. Frontend normalizes too. 
- **Verdict GAP + ISSUE** (silent renormalization changes requested exposure; versioned policy required). 

### 16. Currency conversion

- **No FX; no currency conversion; single portfolio `currency`;** instrument currency (`securities.currency`) not used; `avg_cost`,`current_price`,`portfolio_value`,`var_dollar`,`market_value`,`value`,`pnl`,`gain_loss` all assumed same currency. `HoldingIn` has no `currency`. Portfolio `currency` doesn't validate. `Portfolio` created `currency`. `frontend` `Currency` enum but no conversion; formatters hardcode `USD`. 
- **`portfolio_value`** `RiskRequest`; `var_dollar`. `MarketDataService`. 
- **Verdict GAP.** 

### 17. Market-value calculation

- **Holdings:** `market_value=quantity * current_price`; `current_price` `MarketDataService.get_latest_prices`; `weight=market_value/Σmarket_value`; `cost=quantity * avg_cost`; `gain_loss=market_value - cost`; `gain_loss_pct=gain_loss/cost*100`. `pnl=Σmarket_value - Σcost`; `return_pct=pnl/Σcost*100`. `value` in `PortfolioOut` = `portfolio.value`, **not actual cost**; `market_value`,`pnl`,`return_pct`. `PortfolioSummary.value`. 
- **Missing price:** `current_price=None`,`market_value=0`, excluded from `total_market_value`, `gain_loss=0`, `gain_loss_pct=0`. `pnl` only if `total_market_value>0`; i.e. **not "unrealized pnl unknown"**; `pnl` understates. `return_pct`. `holdings` `market_value`. 
- `get_latest_prices` uses 5-day cache; no `as_of`; no staleness; no source. `_to_out` `asyncio.wait_for(...,timeout=10)`. 
- **No synthetic production;** dev `MarketDataService` synthetic. 
- **Portfolio rebalancing?** no. **Currency?** no. **Price positive check:** `math.isfinite(price)` but **not `price > 0`.** `avg_cost>0`,`quantity>0`. 
- `PortfolioService` `_to_out` `value`. 
- **Verdict ISSUE + GAP.** 

### 18. Portfolio rebalancing assumptions

- **Risk `portfolio_returns`** uses *current* `w`, returns weighted per period **assuming returns computed on rebalanced portfolio at constant `w`.** `_align_weights` renormalized. 
- **Monte Carlo** `daily_asset_returns @ w`; `cumprod(1 + w·r_t)`; **resets weights to `w` every day**, i.e. **daily rebalancing**. No **buy-and-hold** mode; no rebalancing schedule; no transaction costs; no drift; no target weights; no threshold rebalancing; no contributions/withdrawals; no contribution schedule; no fixed shares. 
- **No** `rebalancing` flag in API; no `portfolio rebalancing` in holdings. 
- **Verdict DOC-ISSUE + GAP; preserve current formula; don't change.** 

### 19. Monte Carlo distribution assumptions

**Currently implemented** (not GBM as docstring claims):
- per-asset per-day returns `r_t ~ N(μ, Σ)` with cross-asset correlation from `Σ`, `μ`,`Σ` estimated from historical **log returns**; **no serial correlation; no volatility clustering; no regime switching; no fat tails; no jumps; no skew; no kurtosis; no stochastic volatility; no mean reversion; no interest rates; no dividends; no inflation.** 
- **Arithmetic compounding `cumprod(1 + r_p,t)`.** Since `r_p,t ~ N(μ_p,σ_p²)`, `1+r` can be `<0`, portfolio value can go negative; total-loss `r=-1` absorbing not modeled; prices aren't simulated; **no `exp(N - σ²/2)`.** 
- **Correlated asset paths** `z ~ N(0,I)`, `ε = z L^T`, `L=chol(Σ+ridge)`. `Σ` constant; `corr_shocks`. Correlation across time independent. Cholesky ridge can shift correlation. `num_simulations`, `time_horizon`. 
- **Drift** `μ_d`; `port_mu`,`port_sigma`,`port_var` computed but **unused.** **No `σ²/2` correction.** 
- **Final `final_values`, percentiles;** `initial_value`. 
- **Verdict ISSUE + DOC-ISSUE** (docstring says GBM; actual algorithm simpler; "Correlated GBM" in `SimulationService`; `app/api` says "Run a Monte Carlo simulation using correlated GBM"; `frontend` says GBM? **API docstrings**; requirement asks document assumptions; not to fix). 

### 20. Random seed control

- `random_seed` `int|None`. `np.random.default_rng(seed)`. Same `M`,`T`,`k`,`w`,`μ`,`Σ`, NumPy version, ordering, `cholesky`, inputs + same seed → same `paths`. Different seed → differ. `test_reproducibility`, `test_different_seeds_differ`. 
- `SimulationService` `random_seed`; **seeded requests bypass cache**; `sample_paths` chart sampling uses `np.random.default_rng(req.random_seed)`. 
- **Synthetic market data seed** uses Python `hash(ticker)`, which is **salted per process**; would affect reproducibility if provider fails. 
- `sample_prices` test uses `np.random.seed`. 
- **Convergence tests** absent. 
- **Verdict OK mechanics + ISSUE** synthetic; document. 

### 21. Simulation convergence and path-count sensitivity

- `num_simulations` `M`; `max_simulations=100_000`; API min 100; `default_simulations=10_000`. No **convergence diagnostic**; no **standard error**; no **stability**; no **path-count sensitivity test**; no `num_simulations` recommendation per confidence; no variance reduction; no confidence intervals around VaR/CVaR outputs; percentiles for `p5`,`p50`,`p95`, etc. `paths_sample` only 50 for chart. 
- VaR/CVaR tail at `alpha=5%` needs enough tail observations (`M*alpha`, `M*(1-c)`); 100k at 99% ~1000 tail; 1000 at 99% ~10; no minimum. 
- `sample_paths`. 
- **Verdict GAP.** 

### 22. Stress scenario consistency and shock units

- **No backend stress testing.** Frontend `STRESS_SCENARIOS`: `market_crash` `impact=25`, `rate_hike` `15`, `sector_shock` `18`, `vol_spike` `20`, `liquidity_crisis` `30`; `parameters` ignored. `lossPct=-(impact/100)`, `lossAmount=totalValue*lossPct`, per-holding `impactPct=-(impact/100)*(0.7 + Math.random()*0.6)`. **Not reproducible; not scenario-consistent; per-holding shocks random; no correlation; no sector matching; `sector_shock.parameters.sector='technology'` unused; `market_crash.parameters.decline=.25` unused; `rate_hike` params unused; `vol_spike` params unused; `liquidity_crisis`.** 
- **No shock units** (return %, price %, bps, vol pts, FX %, `decline`, `rateHike`, `duration`, `correlation`, `spreadMultiplier`, `depth`, `vix`); no `StressScenario` persistence; no version. 
- **Verdict ISSUE + GAP.** Requirement explicitly says document stress testing; currently **stress page output is illustrative random mock; cannot claim correctness.** 

### 23. Numerical rounding only at presentation boundaries

- **Core** NumPy/Pandas `float64`; no rounding in `historical_var`,`parametric`,`CVaR`,`volatility`,`covariance`,`MC`. 
- **`sample_paths`** `round(v,2)` **rounds output chart paths** (not calculation); `RiskService` `_sharpe`,`_sortino` `round(...,4)` **rounds metric output**, arguably presentation but happens in Python calculation boundary. `frontend` `.toFixed`, `Intl.NumberFormat`, `safeNumber`, `formatters`. `PortfolioService` JSON full precision except `sample_paths`. `SimulationResult`. 
- **Sanitization is not rounding; it replaces NaN/Inf.** 
- **Cache key** `risk_key` `weights` `.4f` **truncates for keying**, which is correctness, not presentation! `prices`, `value`. `stable_hash`. 
- **Persistence `Numeric`** then Python `float`; **money persisted numeric but computed binary float;** no `Decimal`. `holdings.weight` numeric. `avg_cost`,`quantity`. 
- **Verdict ISSUE** `_sharpe`,`_sortino`,`sample_paths`,`cache key`. 

### 24. Specific validation & edge cases inventory

**Guard checks required by target; currently?**
- **Zero denominator:** `historical_volatility` returns 0; `_sharpe` `ann_vol==0→None`; `_sortino`; `annualized_return` `cumulative<=0→-1`; `portfolio` `cost>0`; `_max_drawdown`; `historical_var` `var_pct_scaled` no div; `parametric_var` `sqrt(max(...))` not used—**`sqrt` can produce NaN if `w'Σw<0`.** `simulation_summary` `initial_value==0` → div-by-zero; `sample_paths`. `get_portfolio_analytics` checks `prev_close==0`, not `prev_close<0`. `cagr`. 
- **Empty portfolio:** `RiskRequest` `tickers` min_length 1; `HoldingIn` portfolio can have 0 holdings created; `_align_weights` would fail; `PortfolioIn` `holdings` min_length 1 only for PUT; `get_portfolio_analytics` returns zeros; `_to_out`. `run_simulation`. `sample_covariance`. `historical_var`. `get_prices` raises if no tickers. 
- **Invalid confidence level:** API `[0.90,1.0)`; `simulation`. `historical_var`. `parametric`. `norm.ppf`. **API rejects `<0.90`,`≥1.0`, NaN;** FastAPI NaN check. 
- **NaN / infinity:** `log_returns` scrub; `sample_covariance` `nan_to_num`; `cholesky` scrub; `mean_ret` `nan_to_num`; `sanitize_numeric` output; `PortfolioService` output; market_data checks `math.isfinite` in output; `DailyPrice`. **Pydantic would reject NaN/Inf `gt=0`, BUT `CaseConversionMiddleware` uses `json.loads` + `json.dumps` on raw JSON containing `NaN`/`Infinity`, then FastAPI receives them; rejection can happen in Pydantic `gt=0`, but FastAPI's `RequestValidationError` serialization of `input=nan` can itself fail `ValueError('Out of range float values are not JSON compliant')`, yielding **500 not 422** (probe `portfolio_value=NaN`, `weights=[NaN]`, raw JSON; `weights=[NaN]` alternatively reaches `portfolio_returns` ValueError→422 because `_align_weights` doesn't check `total` NaN).** `_get_ticker_prices` would `json.dumps(NaN)`. 
- **Non-positive prices:** `log_returns` drops resulting inf/NaN; **does not reject**; `_get_ticker_prices` doesn't filter; `get_prices`. `simple_returns`. `DailyPrice.close`. `market_value`. 
- **Missing data:** per-ticker failure drop + reweight; complete-case `dropna`; no `min_periods`; `sample_covariance` zeros; no explicit `FAILED_PRECONDITION`; synthetic in dev. 
- **Insufficient history:** API `lookback_days≥30`; **minimum observation check absent**; `sample_covariance len<2→zeros`; `historical_volatility len<2→0`; historical VaR would return `-percentile(...)` on 1 point rather than reject; parametric zeros; **`historical` VaR `len==0→0`,** which reports "no risk" rather than error. 
- **Invalid weights:** `_align_weights` Σw=1 after renorm; `portfolio_returns` Σw±1e-4; **no non-negative; no NaN check in `_align_weights`; no original Σw check; no `leverage`.** 
- **Non-positive path count:** API `num_simulations≥100`; function accepts `M≤0`, `M`; `sample_paths` `min`. 
- **Covariance non-positive-definite:** `cholesky` **regularizes**; no reject; `parametric_var`,`parametric_cvar` **can produce NaN** if `w'Σw<0`; `sample_covariance`; `correlation`. `FAILED_PRECONDITION`. 

### 25. Known documented issues (not fixed in Phase 0; requirement workflow)

Each item below would need: **issue id; ambiguity; currently observed output; correct convention options; regression/golden test pinning current output; old vs new; explicit `calculation_version` bump + changelog; review; rollout.**

1. `FCR-001 HistoricalVaR-CVaR-NegativeLoss` — `historical_var`,`historical_cvar`,`parametric_var`,`parametric_cvar`,`var_from_simulations`,`cvar_from_simulations`,`simulation_summary`. Currently negative outputs; docstrings say positive. Consider `max(0, ...)` but don't change. 
2. `FCR-002 ParametricCVaR-AbsoluteValue` — `parametric_cvar` applies `abs`. Remove only versioned. 
3. `FCR-003 LogReturn-SimpleReturn-Mismatch` — `annualized_return`, `_max_drawdown`, `_sortino`, `_sharpe`, `historical_var`,`parametric`,MC. 
4. `FCR-004 Sortino-DownsideDeviation` — wrong target; `pandas.std` on negative only; no MAR; numerator/denominator target. 
5. `FCR-005 MonteCarlo-NotGBM` — arithmetic compounding; no `σ²/2`; no exponentiation; negative value; rebalancing. 
6. `FCR-006 MonteCarloMethodMisroute` — `RiskMethod.monte_carlo`. 
7. `FCR-007 WeightNormalizationSilentReweight` — `_align_weights`, frontend; dropped tickers; leverage; shorts. 
8. `FCR-008 AnalyticsDuplicateInconsistent` — `PortfolioService.get_portfolio_analytics`. 
9. `FCR-009 CacheCorrectness` — incomplete keys; wrong `risk`/`sim` results; `portfolio_value`,`lookback`,`confidence`,`weights` order; no invalidation; no versioning; `KEYS`; synthetic cached. 
10. `FCR-010 SanitizeToZero` — NaN/Inf→0 vs honest error. 
11. `FCR-011 SyntheticMarketData` — silent substitute in dev; `hash()`. 
12. `FCR-012 ValueWeightPersistence` — `portfolio.value`,`holdings.weight`; `value`,`market_value`. 
13. `FCR-013 PrecisionDecimal` — persisted numeric + API `float`; money `Decimal`. 
14. `FCR-014 FXCurrency` — no conversion; currency metadata. 
15. `FCR-015 ConfidenceRiskFreeMAR` — hardcoded `.05`,`.05/252`; confidence bounds; `MAR`. 
16. `FCR-016 HorizonScaling` — sqrt-time VaR/CVaR approximation; horizon scaling on log returns; monthly/annual. 
17. `FCR-017 CVaRHorizon` — `sqrt(T)` CVaR; no `CVaR >= VaR`. 
18. `FCR-018 StressMock` — frontend random; no backend. 
19. `FCR-019 PortfolioAnalyticsReturnShape` — percent vs fraction; `var`; `max_drawdown`. 
20. `FCR-020 InputValidation` — ticker length; duplicate; positive price; insufficient observations; `nan`. 

## Required conclusions for migration

- **Preserve formulas initially.** gRPC `CalculateRisk`,`CalculateVolatilityMetrics`,`CalculateCovariance`,`CalculateDrawdown`,`RunMonteCarlo`,`RunStressTest` must call current Python functions; outputs match within documented tolerance; `CalculationVersion=legacy-python-1`; `EngineVersion`. 
- **Commit golden tests first.** Every existing metric incl. empty, insufficient data, NaN/Inf, zero denominator, invalid confidence, invalid weights, missing data, insufficient history, `non-positive` prices, `non-positive` paths, covariance non-PD, `1e-4` weights, shorts if supported, horizon `1`,`5`,`10`,`252`, confidence `.90`,`.95`,`.99`, `lookback`, `sample vs population`. 
- **Document actual conventions** (this document + `risk-engine-inventory.md`). 
- **No silent corrections.** Candidate fixes are separate versioned issues, explicitly approved. 
- **Recommendation layer** receives deterministic outputs + facts; cannot invent VaR/CVaR; no trades; no hidden formula changes. 
- **Risk snapshot** + `calculation_version`. 
