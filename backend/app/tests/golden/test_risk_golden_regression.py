"""Golden regression tests for ALL currently implemented quantitative metrics.

Baseline was captured from the current implementation BEFORE any formula
changes (Phase 0). These tests pin existing behavior, including known
correctness concerns documented in docs/architecture/financial-correctness-review.md.
They are intentionally NOT tests asserting the formula is correct; they prove
we didn't silently change outputs. Any intentional formula correction must:
  1. add a documented issue,
  2. record old + new outputs,
  3. update this fixture explicitly,
  4. bump calculation version.

Deterministic synthetic prices; no network; no randomness except explicit seeds.
"""
from __future__ import annotations

import json
import math
from pathlib import Path

import numpy as np
import pandas as pd
import pytest

from app.analytics.covariance import (
    cholesky_decompose,
    correlation_from_covariance,
    ewma_covariance,
    generate_correlated_normals,
    sample_covariance,
)
from app.analytics.cvar import (
    cvar_from_simulations,
    historical_cvar,
    parametric_cvar,
)
from app.analytics.monte_carlo import run_simulation, sample_paths, simulation_summary
from app.analytics.returns import (
    annualized_return,
    cagr,
    cumulative_returns,
    log_returns,
    portfolio_returns,
    rolling_returns,
    simple_returns,
)
from app.analytics.var import historical_var, parametric_var, var_from_simulations
from app.analytics.volatility import (
    ewma_volatility,
    historical_volatility,
    parkinson_volatility,
    portfolio_volatility,
    rolling_volatility,
)
from app.services.risk_service import RiskService

FIXTURE = Path(__file__).parent / "fixtures" / "risk_golden_baseline.json"

with FIXTURE.open(encoding="utf-8") as f:
    GOLDEN: dict = json.load(f)

OUT: dict = GOLDEN["outputs"]
RTOL = GOLDEN["tolerance"]["rtol"]
ATOL = GOLDEN["tolerance"]["atol"]


def assert_close(actual, expected, rtol=RTOL, atol=ATOL):
    """Recursive numeric comparison; `None` == `None`; dict/list recursion."""
    if expected is None:
        assert actual is None
    elif isinstance(expected, bool):
        assert actual == expected
    elif isinstance(expected, (int, float)):
        assert actual is not None
        a = float(actual)
        assert math.isfinite(a)
        np.testing.assert_allclose(a, float(expected), rtol=rtol, atol=atol)
    elif isinstance(expected, list):
        assert len(actual) == len(expected), f"length {len(actual)} != {len(expected)}"
        for a, e in zip(actual, expected):
            assert_close(a, e, rtol=rtol, atol=atol)
    elif isinstance(expected, dict):
        assert set(actual.keys()) == set(expected.keys()), (actual.keys(), expected.keys())
        for key in expected:
            assert_close(actual[key], expected[key], rtol=rtol, atol=atol)
    else:
        assert actual == expected


def build_inputs():
    n = GOLDEN["n_observations"]
    k = GOLDEN["k_assets"]
    rng = np.random.default_rng(GOLDEN["random_seed"])
    dates = pd.bdate_range("2024-01-01", periods=n + 1)
    rets = rng.normal(0.0005, 0.015, size=(n, k))
    prices = pd.DataFrame(
        100 * np.exp(np.vstack([np.zeros((1, k)), rets]).cumsum(axis=0)),
        index=dates,
        columns=GOLDEN["tickers"],
    )
    log_ret = log_returns(prices)
    w = np.array(GOLDEN["weights"])
    port_ret = portfolio_returns(log_ret, w)
    cov = sample_covariance(log_ret)
    mu = log_ret.mean().values
    return prices, log_ret, port_ret, w, cov, mu


# ── returns & price transformations ─────────────────────────────────────────

def test_golden_simple_returns():
    prices, *_ = build_inputs()
    assert_close(simple_returns(prices["AAA"]).to_numpy(), OUT["simple_returns"])
    assert_close(simple_returns(prices).to_numpy(), OUT["simple_returns_df"])


def test_golden_log_returns():
    prices, log_ret, *_ = build_inputs()
    assert_close(log_ret.to_numpy(), OUT["log_returns"])


def test_golden_portfolio_returns():
    _, _, port_ret, *_ = build_inputs()
    assert_close(port_ret.to_numpy(), OUT["portfolio_returns"])


def test_golden_annualized_return():
    _, _, port_ret, *_ = build_inputs()
    assert_close(annualized_return(port_ret), OUT["annualized_return"])


def test_golden_cumulative_returns():
    _, _, port_ret, *_ = build_inputs()
    assert_close(cumulative_returns(port_ret).to_numpy(), OUT["cumulative_returns"])


def test_golden_cagr():
    assert_close(cagr(100.0, 110.0, 2.0), OUT["cagr"])


def test_golden_rolling_returns():
    _, _, port_ret, *_ = build_inputs()
    got = rolling_returns(port_ret, window=21).dropna().to_numpy()
    assert_close(got, OUT["rolling_returns"])


# ── volatility ──────────────────────────────────────────────────────────────

def test_golden_historical_volatility():
    _, _, port_ret, *_ = build_inputs()
    assert_close(historical_volatility(port_ret), OUT["historical_volatility"])


def test_golden_ewma_volatility():
    _, _, port_ret, *_ = build_inputs()
    assert_close(ewma_volatility(port_ret), OUT["ewma_volatility"])


def test_golden_portfolio_volatility():
    *_, w, cov, _ = build_inputs()
    assert_close(portfolio_volatility(w, cov), OUT["portfolio_volatility"])


def test_golden_parkinson_volatility():
    prices, *_ = build_inputs()
    high = prices["AAA"] * 1.01
    low = prices["AAA"] * 0.99
    assert_close(parkinson_volatility(high, low), OUT["parkinson_volatility"])


def test_golden_rolling_volatility():
    _, _, port_ret, *_ = build_inputs()
    got = rolling_volatility(port_ret).dropna().to_numpy()
    assert_close(got, OUT["rolling_volatility"])


# ── covariance / correlation ────────────────────────────────────────────────

def test_golden_sample_covariance():
    *_, cov, _ = build_inputs()
    assert_close(cov, OUT["sample_covariance"])


def test_golden_ewma_covariance():
    _, log_ret, *_ = build_inputs()
    assert_close(ewma_covariance(log_ret), OUT["ewma_covariance"])


def test_golden_ledoit_wolf_covariance():
    pytest.importorskip("sklearn")
    _, log_ret, *_ = build_inputs()
    from app.analytics.covariance import ledoit_wolf_covariance

    assert_close(ledoit_wolf_covariance(log_ret), OUT["ledoit_wolf_covariance"])


def test_golden_correlation_from_covariance():
    *_, cov, _ = build_inputs()
    assert_close(correlation_from_covariance(cov), OUT["correlation_from_covariance"])


def test_golden_cholesky_decompose():
    *_, cov, _ = build_inputs()
    assert_close(cholesky_decompose(cov), OUT["cholesky_decompose"])


def test_golden_generate_correlated_normals():
    *_, cov, _ = build_inputs()
    L = cholesky_decompose(cov)
    got = generate_correlated_normals(L, 5, rng=np.random.default_rng(123))
    assert_close(got, OUT["generate_correlated_normals"])


# ── VaR ─────────────────────────────────────────────────────────────────────

def test_golden_historical_var_confidence_horizon():
    _, _, port_ret, *_ = build_inputs()
    assert_close(historical_var(port_ret, 0.95, 1, 100_000.0), OUT["historical_var_95_1d"])
    assert_close(historical_var(port_ret, 0.99, 1, 100_000.0), OUT["historical_var_99_1d"])
    assert_close(historical_var(port_ret, 0.95, 10, 100_000.0), OUT["historical_var_95_10d"])
    assert_close(historical_var(port_ret, 0.99, 10, 100_000.0), OUT["historical_var_99_10d"])


def test_golden_parametric_var_confidence_horizon():
    *_, w, cov, mu = build_inputs()
    assert_close(parametric_var(w, mu, cov, 0.95, 1, 100_000.0), OUT["parametric_var_95_1d"])
    assert_close(parametric_var(w, mu, cov, 0.99, 10, 100_000.0), OUT["parametric_var_99_10d"])


def test_golden_var_from_simulations():
    _, _, port_ret, *_ = build_inputs()
    sim = port_ret.iloc[:100].to_numpy()
    assert_close(var_from_simulations(sim, 0.95, 100_000.0), OUT["var_from_simulations"])


# ── CVaR / Expected Shortfall ───────────────────────────────────────────────

def test_golden_historical_cvar_confidence_horizon():
    _, _, port_ret, *_ = build_inputs()
    assert_close(historical_cvar(port_ret, 0.95, 1, 100_000.0), OUT["historical_cvar_95_1d"])
    assert_close(historical_cvar(port_ret, 0.99, 1, 100_000.0), OUT["historical_cvar_99_1d"])
    assert_close(historical_cvar(port_ret, 0.95, 10, 100_000.0), OUT["historical_cvar_95_10d"])
    assert_close(historical_cvar(port_ret, 0.99, 10, 100_000.0), OUT["historical_cvar_99_10d"])


def test_golden_parametric_cvar_confidence_horizon():
    *_, w, cov, mu = build_inputs()
    assert_close(parametric_cvar(w, mu, cov, 0.95, 1, 100_000.0), OUT["parametric_cvar_95_1d"])
    assert_close(parametric_cvar(w, mu, cov, 0.99, 10, 100_000.0), OUT["parametric_cvar_99_10d"])


def test_golden_cvar_from_simulations():
    _, _, port_ret, *_ = build_inputs()
    sim = port_ret.iloc[:100].to_numpy()
    assert_close(cvar_from_simulations(sim, 0.95, 100_000.0), OUT["cvar_from_simulations"])


# ── Monte Carlo ─────────────────────────────────────────────────────────────

def test_golden_monte_carlo_paths_full():
    *_, w, cov, mu = build_inputs()
    paths = run_simulation(
        weights=w, mean_returns=mu, cov_matrix=cov, portfolio_value=100_000.0,
        num_simulations=1000, time_horizon=30, random_seed=42,
    )
    assert_close(paths, OUT["mc_paths"])


def test_golden_monte_carlo_summary():
    *_, w, cov, mu = build_inputs()
    paths = run_simulation(
        weights=w, mean_returns=mu, cov_matrix=cov, portfolio_value=100_000.0,
        num_simulations=1000, time_horizon=30, random_seed=42,
    )
    assert_close(simulation_summary(paths, confidence_level=0.95), OUT["mc_summary"])
    assert_close(simulation_summary(paths, confidence_level=0.99), OUT["mc_summary_99"])


def test_golden_monte_carlo_reproducibility():
    *_, w, cov, mu = build_inputs()
    kwargs = dict(
        weights=w, mean_returns=mu, cov_matrix=cov,
        num_simulations=100, time_horizon=10, random_seed=42,
    )
    p1 = run_simulation(**kwargs)
    p2 = run_simulation(**kwargs)
    np.testing.assert_array_equal(p1, p2)


def test_golden_monte_carlo_sample_paths():
    *_, w, cov, mu = build_inputs()
    paths = run_simulation(
        weights=w, mean_returns=mu, cov_matrix=cov, portfolio_value=100_000.0,
        num_simulations=1000, time_horizon=30, random_seed=42,
    )
    got = sample_paths(paths, n_paths=3, rng=np.random.default_rng(7))
    assert_close(got, OUT["mc_sample_paths"])


# ── risk-service auxiliary metrics ──────────────────────────────────────────

def test_golden_sharpe_sortino_max_drawdown():
    _, _, port_ret, *_ = build_inputs()
    ann_return = annualized_return(port_ret)
    ann_vol = historical_volatility(port_ret)
    assert_close(RiskService._sharpe(ann_return, ann_vol), OUT["sharpe"])
    assert_close(RiskService._sortino(port_ret, ann_return), OUT["sortino"])
    assert_close(RiskService._max_drawdown(port_ret), OUT["max_drawdown"])
