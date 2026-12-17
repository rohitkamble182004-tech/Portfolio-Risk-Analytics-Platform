"""Deterministic metric functions.

Every public function declares its inputs and assumptions in its docstring.
No function fabricates missing inputs: unavailable inputs raise
``QuantValidationError`` or are surfaced as unavailable by the caller.

Conventions
-----------
* Returns: simple ``P_t/P_{t-1}-1`` and log ``ln(P_t/P_{t-1})``.
* Annualization: ``sqrt(252)`` for daily volatility, ``252`` periods/year for
  daily return scaling (configurable by ``periods_per_year``).
* Risk-free/benchmark inputs are annualized rates supplied by caller; daily
  conversion divides by ``periods_per_year``.
* VaR/CVaR are reported as positive loss magnitudes (fraction of value).
"""

from __future__ import annotations

import math
from dataclasses import dataclass

import numpy as np
import pandas as pd
from scipy.stats import norm

from app.quant.errors import InsufficientDataError, QuantValidationError


def _as_series(values: pd.Series | np.ndarray | list[float], name: str = "series") -> pd.Series:
    series = pd.Series(values, dtype=float).dropna()
    if series.empty:
        raise InsufficientDataError(f"{name}: no observations")
    if not np.isfinite(series.to_numpy()).all():
        raise QuantValidationError(f"{name}: non-finite values")
    return series


def simple_returns(prices: pd.Series | np.ndarray | list[float]) -> pd.Series:
    """Simple returns.

    Inputs: price series ordered oldest->newest, strictly positive.
    Assumption: prices are observed at uniform frequency; no carry/adjustment.
    Formula: ``r_t = P_t / P_{t-1} - 1``.
    """
    p = _as_series(prices, "prices")
    if (p.to_numpy() <= 0).any():
        raise QuantValidationError("prices must be positive")
    returns = p.pct_change().dropna()
    if returns.empty:
        raise InsufficientDataError("at least 2 price points required for returns")
    return returns.astype(float)


def log_returns(prices: pd.Series | np.ndarray | list[float]) -> pd.Series:
    """Log returns.

    Inputs: positive price series ordered oldest->newest.
    Assumption: continuous compounding; same sampling frequency throughout.
    Formula: ``r_t = ln(P_t / P_{t-1})``.
    """
    p = _as_series(prices, "prices")
    if (p.to_numpy() <= 0).any():
        raise QuantValidationError("prices must be positive")
    returns = np.log(p / p.shift(1)).replace([np.inf, -np.inf], np.nan).dropna()
    if returns.empty:
        raise InsufficientDataError("at least 2 price points required for returns")
    return returns.astype(float)


def annualize_return(mean_period_return: float, periods_per_year: int = 252) -> float:
    """Annualize an arithmetic mean period return.

    Inputs: mean period return (simple), periods_per_year (252 daily).
    Assumption: returns are i.i.d. enough for linear scaling; reported as
    arithmetic annualized return ``mu * periods_per_year``.
    """
    return float(mean_period_return * periods_per_year)


def annualize_volatility(period_volatility: float, periods_per_year: int = 252) -> float:
    """Annualize volatility.

    Inputs: period volatility (std dev of returns), periods_per_year.
    Assumption: square-root-of-time scaling (i.i.d., no autocorrelation).
    Formula: ``sigma_annual = sigma_period * sqrt(periods_per_year)``.
    """
    return float(period_volatility * math.sqrt(periods_per_year))


def volatility(returns: pd.Series | np.ndarray | list[float], periods_per_year: int = 252) -> dict[str, float]:
    """Daily/period and annualized volatility.

    Inputs: arithmetic returns series (>=2 observations).
    Assumption: sample standard deviation (ddof=1); sqrt-time annualization.
    """
    r = _as_series(returns, "returns")
    if len(r) < 2:
        raise InsufficientDataError("volatility requires >= 2 return observations")
    daily = float(r.std(ddof=1))
    return {
        "daily_volatility": daily,
        "annualized_volatility": annualize_volatility(daily, periods_per_year),
    }


def beta_alpha(
    asset_returns: pd.Series | np.ndarray | list[float],
    benchmark_returns: pd.Series | np.ndarray | list[float],
    risk_free_rate_annual: float = 0.0,
    periods_per_year: int = 252,
) -> dict[str, float]:
    """Beta and CAPM alpha vs benchmark.

    Inputs: aligned asset/benchmark return series, annual risk-free rate.
    Assumptions: OLS beta ``Cov(a,b)/Var(b)``; alpha annualized as
    ``(mean_a - rf_d - beta*(mean_b-rf_d)) * periods_per_year``.
    Edge case: zero benchmark variance raises InsufficientDataError.
    """
    a = _as_series(asset_returns, "asset_returns")
    b = _as_series(benchmark_returns, "benchmark_returns")
    n = min(len(a), len(b))
    if n < 2:
        raise InsufficientDataError("beta requires >= 2 aligned return observations")
    a, b = a.iloc[-n:].reset_index(drop=True), b.iloc[-n:].reset_index(drop=True)
    bench_var = float(b.var(ddof=1))
    if bench_var <= 0 or not math.isfinite(bench_var):
        raise InsufficientDataError("benchmark variance is zero; beta undefined")
    cov = float(np.cov(a.to_numpy(), b.to_numpy(), ddof=1)[0, 1])
    bta = cov / bench_var
    rf_d = risk_free_rate_annual / periods_per_year
    alpha = (float(a.mean()) - rf_d - bta * (float(b.mean()) - rf_d)) * periods_per_year
    return {"beta": float(bta), "alpha": float(alpha)}


def sharpe_ratio(
    returns: pd.Series | np.ndarray | list[float],
    risk_free_rate_annual: float = 0.0,
    periods_per_year: int = 252,
) -> float | None:
    """Sharpe ratio.

    Inputs: period returns, annual risk-free rate, periods_per_year.
    Assumption: arithmetic mean excess return / sample standard deviation,
    annualized via mean*ppy and std*sqrt(ppy) (equivalent ratio scaling).
    Edge case: zero volatility returns None (documented, no div-by-zero).
    """
    r = _as_series(returns, "returns")
    if len(r) < 2:
        raise InsufficientDataError("sharpe requires >= 2 return observations")
    vol = float(r.std(ddof=1))
    if vol == 0:
        return None
    rf_d = risk_free_rate_annual / periods_per_year
    excess = float(r.mean()) - rf_d
    return float((excess * periods_per_year) / (vol * math.sqrt(periods_per_year)))


def sortino_ratio(
    returns: pd.Series | np.ndarray | list[float],
    risk_free_rate_annual: float = 0.0,
    minimum_acceptable_return_annual: float = 0.0,
    periods_per_year: int = 252,
) -> float | None:
    """Sortino ratio.

    Inputs: returns, annual risk-free rate, annual MAR (default 0), periods/year.
    Assumption: downside deviation uses returns below MAR/ppy, with ddof=0 over
    downside sample (common Sortino convention); annualized by sqrt(ppy).
    Edge case: no downside / zero downside deviation returns None.
    """
    r = _as_series(returns, "returns")
    if len(r) < 2:
        raise InsufficientDataError("sortino requires >= 2 return observations")
    mar_d = minimum_acceptable_return_annual / periods_per_year
    downside = r[r < mar_d] - mar_d
    if downside.empty:
        return None
    downside_dev = float(np.sqrt(np.mean(np.square(downside.to_numpy()))))
    if downside_dev == 0:
        return None
    rf_d = risk_free_rate_annual / periods_per_year
    ann_excess = (float(r.mean()) - rf_d) * periods_per_year
    ann_downside = downside_dev * math.sqrt(periods_per_year)
    return float(ann_excess / ann_downside)


def treynor_ratio(
    returns: pd.Series | np.ndarray | list[float],
    benchmark_returns: pd.Series | np.ndarray | list[float],
    risk_free_rate_annual: float = 0.0,
    periods_per_year: int = 252,
) -> float | None:
    """Treynor ratio.

    Inputs: asset returns, benchmark returns, annual risk-free rate.
    Assumption: ``(annualized_return - rf) / beta``; beta from OLS vs benchmark.
    Edge case: beta is zero returns None.
    """
    r = _as_series(returns, "returns")
    b = beta_alpha(r, benchmark_returns, risk_free_rate_annual, periods_per_year)["beta"]
    if b == 0:
        return None
    ann = annualize_return(float(r.mean()), periods_per_year)
    return float((ann - risk_free_rate_annual) / b)


def max_drawdown(returns: pd.Series | np.ndarray | list[float]) -> dict[str, float | int | None]:
    """Maximum drawdown and duration.

    Inputs: period returns series.
    Assumption: wealth index starts at 1 and compounds as ``(1+r).cumprod()``;
    drawdown is ``(wealth/peak - 1)`` (negative). Duration is the number of
    periods from peak to trough for the max-drawdown episode.
    Edge case: empty/constant-positive series => 0 drawdown, 0 duration.
    """
    r = _as_series(returns, "returns")
    wealth = (1 + r).cumprod()
    peak = wealth.cummax()
    dd = wealth / peak - 1
    if dd.empty:
        return {"max_drawdown": 0.0, "max_drawdown_duration": 0}
    min_idx = int(np.argmin(dd.to_numpy()))
    trough_value = float(dd.iloc[min_idx])
    # duration: periods from the peak preceding trough to trough
    peak_idx = int(np.argmax(wealth.iloc[: min_idx + 1].to_numpy())) if min_idx >= 0 else 0
    duration = min_idx - peak_idx
    return {
        "max_drawdown": float(trough_value),
        "max_drawdown_duration": int(max(duration, 0)),
    }


def historical_var(
    returns: pd.Series | np.ndarray | list[float],
    confidence: float = 0.95,
    horizon_days: int = 1,
    portfolio_value: float = 1.0,
) -> dict[str, float]:
    """Historical Value-at-Risk.

    Inputs: return series, confidence (e.g. 0.95/0.99), horizon in days,
    portfolio value.
    Assumption: empirical percentile of realized returns; no distribution fit.
    Horizon scaling uses sqrt(horizon). Reported as positive loss magnitude.
    Requires >= 2 observations (>=30 recommended for annualized reporting; the
    caller enforces policy).
    """
    r = _as_series(returns, "returns")
    if len(r) < 2:
        raise InsufficientDataError("historical VaR requires >= 2 return observations")
    alpha = 1 - confidence
    var_pct = -float(np.percentile(r.to_numpy(), alpha * 100))
    scaled = var_pct * math.sqrt(horizon_days)
    return {"var_pct": float(scaled), "var_dollar": float(scaled * portfolio_value)}


def parametric_var(
    returns: pd.Series | np.ndarray | list[float],
    confidence: float = 0.95,
    horizon_days: int = 1,
    portfolio_value: float = 1.0,
) -> dict[str, float]:
    """Parametric (variance-covariance) VaR.

    Inputs: return series, confidence, horizon, portfolio value.
    Assumption: returns are normally distributed with sample mean/std.
    Formula: ``VaR = -(mu*h + z_alpha * sigma * sqrt(h))``.
    """
    r = _as_series(returns, "returns")
    if len(r) < 2:
        raise InsufficientDataError("parametric VaR requires >= 2 return observations")
    mu = float(r.mean()) * horizon_days
    sigma = float(r.std(ddof=1)) * math.sqrt(horizon_days)
    z = float(norm.ppf(1 - confidence))  # negative for confidence > 0.5
    var_pct = -(mu + z * sigma)
    return {"var_pct": float(var_pct), "var_dollar": float(var_pct * portfolio_value)}


def monte_carlo_var(
    returns: pd.Series | np.ndarray | list[float],
    confidence: float = 0.95,
    horizon_days: int = 1,
    portfolio_value: float = 1.0,
    num_paths: int = 10_000,
    seed: int | None = 42,
) -> dict[str, float]:
    """Monte Carlo VaR.

    Inputs: historical returns (for mean/std calibration), confidence, horizon,
    portfolio value, path count, random seed.
    Assumption: arithmetic-normal daily shocks calibrated to sample mean/std;
    horizon return is the compounded path return over ``horizon_days``.
    Seed-controlled for reproducibility; seed 0 is valid.
    """
    r = _as_series(returns, "returns")
    if len(r) < 2:
        raise InsufficientDataError("Monte Carlo VaR requires >= 2 return observations")
    mu = float(r.mean())
    sigma = float(r.std(ddof=1))
    rng = np.random.default_rng(seed)
    shocks = rng.normal(loc=mu, scale=sigma, size=(num_paths, horizon_days))
    path_returns = np.prod(1 + shocks, axis=1) - 1
    alpha = 1 - confidence
    var_pct = -float(np.percentile(path_returns, alpha * 100))
    return {"var_pct": float(var_pct), "var_dollar": float(var_pct * portfolio_value)}


def historical_cvar(
    returns: pd.Series | np.ndarray | list[float],
    confidence: float = 0.95,
    horizon_days: int = 1,
    portfolio_value: float = 1.0,
) -> dict[str, float]:
    """Historical Expected Shortfall (CVaR).

    Inputs: returns, confidence, horizon, portfolio value.
    Assumption: mean of losses at or beyond historical VaR threshold.
    Edge case: if no tail observations exist, falls back to VaR.
    """
    r = _as_series(returns, "returns")
    if len(r) < 2:
        raise InsufficientDataError("historical CVaR requires >= 2 return observations")
    alpha = 1 - confidence
    threshold = float(np.percentile(r.to_numpy(), alpha * 100))
    tail = r[r <= threshold]
    cvar_pct = -float(tail.mean()) if not tail.empty else -threshold
    scaled = cvar_pct * math.sqrt(horizon_days)
    return {"cvar_pct": float(scaled), "cvar_dollar": float(scaled * portfolio_value)}


def parametric_cvar(
    returns: pd.Series | np.ndarray | list[float],
    confidence: float = 0.95,
    horizon_days: int = 1,
    portfolio_value: float = 1.0,
) -> dict[str, float]:
    """Parametric (normal) Expected Shortfall.

    Inputs: returns, confidence, horizon, portfolio value.
    Assumption: normal distribution; ``ES = sigma*sqrt(h)*phi(z)/alpha - mu*h``.
    """
    r = _as_series(returns, "returns")
    if len(r) < 2:
        raise InsufficientDataError("parametric CVaR requires >= 2 return observations")
    mu = float(r.mean()) * horizon_days
    sigma = float(r.std(ddof=1)) * math.sqrt(horizon_days)
    alpha = 1 - confidence
    z = float(norm.ppf(alpha))
    cvar_pct = sigma * float(norm.pdf(z)) / alpha - mu
    return {"cvar_pct": float(cvar_pct), "cvar_dollar": float(cvar_pct * portfolio_value)}


def monte_carlo_cvar(
    returns: pd.Series | np.ndarray | list[float],
    confidence: float = 0.95,
    horizon_days: int = 1,
    portfolio_value: float = 1.0,
    num_paths: int = 10_000,
    seed: int | None = 42,
) -> dict[str, float]:
    """Monte Carlo Expected Shortfall.

    Inputs/assumptions: same simulation as ``monte_carlo_var``.
    CVaR is mean of simulated returns <= simulated VaR threshold.
    """
    r = _as_series(returns, "returns")
    if len(r) < 2:
        raise InsufficientDataError("Monte Carlo CVaR requires >= 2 return observations")
    mu = float(r.mean())
    sigma = float(r.std(ddof=1))
    rng = np.random.default_rng(seed)
    shocks = rng.normal(loc=mu, scale=sigma, size=(num_paths, horizon_days))
    path_returns = np.prod(1 + shocks, axis=1) - 1
    alpha = 1 - confidence
    threshold = float(np.percentile(path_returns, alpha * 100))
    tail = path_returns[path_returns <= threshold]
    cvar_pct = -float(tail.mean()) if len(tail) else -threshold
    return {"cvar_pct": float(cvar_pct), "cvar_dollar": float(cvar_pct * portfolio_value)}


def covariance_matrix(returns_frame: pd.DataFrame) -> pd.DataFrame:
    """Sample covariance matrix.

    Inputs: DataFrame of aligned returns (rows=observations, cols=assets).
    Assumption: pandas sample covariance (ddof=1); requires >=2 rows.
    """
    if returns_frame.shape[0] < 2:
        raise InsufficientDataError("covariance requires >= 2 return observations")
    return returns_frame.cov().astype(float)


def correlation_matrix(returns_frame: pd.DataFrame) -> pd.DataFrame:
    """Correlation matrix.

    Inputs: aligned returns DataFrame.
    Assumption: Pearson correlation, ddof=1.
    """
    if returns_frame.shape[0] < 2:
        raise InsufficientDataError("correlation requires >= 2 return observations")
    return returns_frame.corr().astype(float)


def concentration_hhi(weights: list[float] | np.ndarray) -> float:
    """Herfindahl-Hirschman Index.

    Inputs: portfolio weights (need not sum to 1; they are normalized).
    Assumption: HHI = sum(w_i^2) after normalization; range (1/N, 1].
    """
    w = np.asarray(weights, dtype=float)
    if w.size == 0 or not np.isfinite(w).all():
        raise QuantValidationError("weights must be finite and non-empty")
    total = float(np.sum(np.abs(w)))
    if total == 0:
        raise QuantValidationError("weights sum to zero")
    wn = np.abs(w) / total
    return float(np.sum(np.square(wn)))


def top_n_weight(weights: list[float] | np.ndarray, n: int = 3) -> float:
    """Top-N concentration weight.

    Inputs: weights, N.
    Assumption: normalized absolute weights, summed over largest N.
    """
    w = np.asarray(weights, dtype=float)
    total = float(np.sum(np.abs(w)))
    if total == 0:
        raise QuantValidationError("weights sum to zero")
    wn = np.sort(np.abs(w) / total)[::-1]
    return float(np.sum(wn[:n]))


def diversification_ratio(weights: list[float] | np.ndarray, cov: np.ndarray) -> float:
    """Diversification ratio.

    Inputs: weights, covariance matrix (same period, not annualized).
    Assumption: ``DR = (w' * sigma) / sqrt(w' Cov w)``; higher means more
    diversification. Returns None-like behavior via caller when vol is zero.
    """
    w = np.asarray(weights, dtype=float)
    c = np.asarray(cov, dtype=float)
    total = float(np.sum(np.abs(w)))
    if total == 0:
        raise QuantValidationError("weights sum to zero")
    wn = np.abs(w) / total
    port_var = float(wn.T @ c @ wn)
    if port_var <= 0:
        return 1.0
    asset_vols = np.sqrt(np.diag(c))
    weighted_vol = float(wn @ asset_vols)
    return float(weighted_vol / math.sqrt(port_var))


def tracking_error(
    asset_returns: pd.Series | np.ndarray | list[float],
    benchmark_returns: pd.Series | np.ndarray | list[float],
    periods_per_year: int = 252,
) -> float:
    """Tracking error (annualized).

    Inputs: aligned asset and benchmark returns.
    Assumption: std dev of active returns ``a-b``, annualized by sqrt(ppy).
    """
    a = _as_series(asset_returns, "asset_returns")
    b = _as_series(benchmark_returns, "benchmark_returns")
    n = min(len(a), len(b))
    if n < 2:
        raise InsufficientDataError("tracking error requires >= 2 observations")
    active = a.iloc[-n:].to_numpy() - b.iloc[-n:].to_numpy()
    return float(np.std(active, ddof=1) * math.sqrt(periods_per_year))


def information_ratio(
    asset_returns: pd.Series | np.ndarray | list[float],
    benchmark_returns: pd.Series | np.ndarray | list[float],
    periods_per_year: int = 252,
) -> float | None:
    """Information ratio.

    Inputs: aligned asset and benchmark returns.
    Assumption: ``IR = annualized(active_mean) / annualized_tracking_error``.
    Edge case: zero tracking error returns None.
    """
    a = _as_series(asset_returns, "asset_returns")
    b = _as_series(benchmark_returns, "benchmark_returns")
    n = min(len(a), len(b))
    if n < 2:
        raise InsufficientDataError("information ratio requires >= 2 observations")
    active = pd.Series(a.iloc[-n:].to_numpy() - b.iloc[-n:].to_numpy())
    te = tracking_error(active, pd.Series(np.zeros(n)), periods_per_year)
    if te == 0:
        return None
    ann_active = annualize_return(float(active.mean()), periods_per_year)
    # TE of active-vs-zero is same as active std annualized
    return float(ann_active / te)


def component_var(
    weights: list[float] | np.ndarray,
    returns_frame: pd.DataFrame,
    confidence: float = 0.95,
) -> dict[str, list[float]]:
    """Component VaR / marginal contribution (parametric, normal).

    Inputs: weights, aligned returns DataFrame (columns in same order as weights),
    confidence.
    Assumption: normal parametric VaR; marginal VaR = z * (Cov*w) / sigma_p;
    component VaR = w_i * marginal_i. Sums to total portfolio VaR.
    """
    if returns_frame.shape[0] < 2:
        raise InsufficientDataError("component VaR requires >= 2 return observations")
    w = np.asarray(weights, dtype=float)
    total = float(np.sum(np.abs(w)))
    if total == 0:
        raise QuantValidationError("weights sum to zero")
    wn = np.abs(w) / total
    cov = returns_frame.cov().to_numpy()
    port_var = float(wn.T @ cov @ wn)
    if port_var <= 0:
        zeros = [0.0 for _ in range(len(wn))]
        return {"marginal_var": zeros, "component_var": zeros}
    port_sigma = math.sqrt(port_var)
    z = float(norm.ppf(confidence))
    marginal = z * (cov @ wn) / port_sigma
    component = wn * marginal
    return {
        "marginal_var": [float(v) for v in marginal],
        "component_var": [float(v) for v in component],
    }
