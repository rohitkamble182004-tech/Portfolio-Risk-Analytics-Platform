from __future__ import annotations

import math

import numpy as np
import pytest

from app.quant.engine import calculate_advanced_risk
from app.quant.errors import InsufficientDataError, QuantValidationError
from app.quant.hygiene import prepare_series
from app.quant.metrics import (
    beta_alpha,
    historical_cvar,
    historical_var,
    max_drawdown,
    monte_carlo_var,
    parametric_var,
    sharpe_ratio,
    sortino_ratio,
    volatility,
)
from app.quant.models import InstrumentInput, RiskRequestInput


# Known-answer fixture (hand-computed)
# prices = [100,110,105,115,120]
# simple returns = [0.10, -0.045454545454545456, 0.09523809523809523, 0.043478260869565216]
# mean = 0.04831545266327875, sample std(ddof=1)=0.06755056819665223
PRICES = [100.0, 110.0, 105.0, 115.0, 120.0]
RETURNS = [0.10, -0.045454545454545456, 0.09523809523809523, 0.043478260869565216]


def test_volatility_known_answer():
    v = volatility(RETURNS, periods_per_year=252)
    assert v["daily_volatility"] == pytest.approx(0.06755056819665223)
    assert v["annualized_volatility"] == pytest.approx(0.06755056819665223 * math.sqrt(252))


def test_sharpe_sortino_known_answer():
    assert sharpe_ratio(RETURNS, risk_free_rate_annual=0.0, periods_per_year=252) == pytest.approx(11.35422031001221)
    assert sortino_ratio(RETURNS, risk_free_rate_annual=0.0, minimum_acceptable_return_annual=0.0, periods_per_year=252) == pytest.approx(16.87364873416846)


def test_max_drawdown_known_answer():
    mdd = max_drawdown(RETURNS)
    assert mdd["max_drawdown"] == pytest.approx(-0.045454545454545525)
    assert mdd["max_drawdown_duration"] == 1


def test_beta_alpha_known_answer():
    benchmark = [0.01, -0.02, 0.015, 0.005]
    out = beta_alpha(RETURNS, benchmark, risk_free_rate_annual=0.0, periods_per_year=252)
    assert out["beta"] == pytest.approx(4.237102228106726)
    assert out["alpha"] == pytest.approx(9.50611966743901)


def test_historical_var_cvar_known_answer():
    hvar = historical_var(RETURNS, confidence=0.95, horizon_days=1)
    hcvar = historical_cvar(RETURNS, confidence=0.95, horizon_days=1)
    # numpy percentile(returns,5) = -0.0321146245 => VaR positive loss 0.0321146245
    assert hvar["var_pct"] == pytest.approx(0.03211462450592885)
    # tail is only the min return (-0.0454545) at 5th percentile
    assert hcvar["cvar_pct"] == pytest.approx(0.045454545454545456)


def test_parametric_var_closed_form_normal():
    # closed form: -(mu + z*sigma) with z = norm.ppf(0.05)
    from scipy.stats import norm

    mu = float(np.mean(RETURNS))
    sigma = float(np.std(RETURNS, ddof=1))
    z = float(norm.ppf(0.05))
    expected = -(mu + z * sigma)
    got = parametric_var(RETURNS, confidence=0.95, horizon_days=1)["var_pct"]
    assert got == pytest.approx(expected)
    assert got == pytest.approx(0.06279534443761747)


def test_monte_carlo_var_seed_controlled_and_stable():
    a = monte_carlo_var(RETURNS, confidence=0.95, horizon_days=1, num_paths=20000, seed=123)
    b = monte_carlo_var(RETURNS, confidence=0.95, horizon_days=1, num_paths=20000, seed=123)
    c = monte_carlo_var(RETURNS, confidence=0.95, horizon_days=1, num_paths=20000, seed=999)
    assert a["var_pct"] == b["var_pct"]  # deterministic
    # within tolerance of parametric normal for this sample (stochastic check)
    p = parametric_var(RETURNS, confidence=0.95, horizon_days=1)["var_pct"]
    assert a["var_pct"] == pytest.approx(p, abs=0.01)
    assert a["var_pct"] != c["var_pct"]


def test_constant_series_zero_vol_no_div_by_zero():
    constant = [0.0, 0.0, 0.0, 0.0]
    v = volatility(constant, periods_per_year=252)
    assert v["daily_volatility"] == 0.0
    assert v["annualized_volatility"] == 0.0
    assert sharpe_ratio(constant, risk_free_rate_annual=0.0) is None
    assert sortino_ratio(constant, risk_free_rate_annual=0.0) is None
    mdd = max_drawdown(constant)
    assert mdd["max_drawdown"] == 0.0


def test_single_price_point_rejected():
    with pytest.raises(InsufficientDataError):
        # engine-level requires >=2 return observations
        calculate_advanced_risk(RiskRequestInput(
            portfolio_id="p1",
            instruments=[InstrumentInput(symbol="A", currency="USD", prices=[100.0], timestamps=["2024-01-01"])],
            base_currency="USD",
        ))


def test_negative_price_rejected():
    with pytest.raises(QuantValidationError):
        prepare_series(
            InstrumentInput(symbol="A", currency="USD", prices=[100.0, -1.0, 101.0], timestamps=["2024-01-01","2024-01-02","2024-01-03"]),
            base_currency="USD",
        )


def test_missing_mid_series_rejected_by_default():
    with pytest.raises(QuantValidationError):
        prepare_series(
            InstrumentInput(symbol="A", currency="USD", prices=[100.0, float("nan"), 101.0], timestamps=["2024-01-01","2024-01-02","2024-01-03"]),
            base_currency="USD",
            missing_policy="REJECT",
        )


def test_multi_currency_alignment_uses_fx_not_original():
    # EUR instrument quoted in EUR, converted via fx_to_base (USD per EUR)
    req = RiskRequestInput(
        portfolio_id="p1",
        base_currency="USD",
        frequency="daily",
        confidence=0.95,
        horizon_days=1,
        monte_carlo_seed=7,
        monte_carlo_paths=5000,
        source="fixture",
        instruments=[
            InstrumentInput(symbol="USEQ", currency="USD", prices=[100, 110, 120, 130], timestamps=["2024-01-01","2024-01-02","2024-01-03","2024-01-04"]),
            InstrumentInput(symbol="EUREQ", currency="EUR", prices=[100, 100, 100, 100], timestamps=["2024-01-01","2024-01-02","2024-01-03","2024-01-04"], fx_to_base=[1.1, 1.2, 1.3, 1.4]),
        ],
    )
    result = calculate_advanced_risk(req)
    # EUREQ is flat in EUR but rises in USD base; portfolio must have moved.
    ann = [m for m in result.metrics if m.name == "return_annualized"][0]
    assert ann.value is not None and ann.value > 0
    # traceability present
    assert ann.currency == "USD"
    assert ann.data_source == "fixture"
    assert ann.inputs_hash


def test_asset_class_dispatch_crypto_tail_and_bond_unavailable():
    req = RiskRequestInput(
        portfolio_id="p1",
        base_currency="USD",
        frequency="daily",
        confidence=0.95,
        horizon_days=1,
        monte_carlo_seed=42,
        monte_carlo_paths=2000,
        source="fixture",
        instruments=[
            InstrumentInput(symbol="BTC", currency="USD", asset_class="CRYPTO",
                            prices=[100, 120, 80, 130, 70, 140], timestamps=[f"2024-01-0{i+1}" for i in range(6)]),
            InstrumentInput(symbol="BOND1", currency="USD", asset_class="BOND",
                            prices=[100, 100.1, 100.2, 100.1, 100.3, 100.2], timestamps=[f"2024-01-0{i+1}" for i in range(6)],
                            detail={}),  # no duration/convexity
        ],
    )
    result = calculate_advanced_risk(req)
    names = {(m.name, m.symbol) for m in result.metrics}
    assert ("crypto_tail_ratio_p95_p50", "BTC") in names
    assert ("crypto_excess_kurtosis", "BTC") in names

    bond_duration = [m for m in result.metrics if m.name == "bond_duration" and m.symbol == "BOND1"][0]
    assert bond_duration.status == "unavailable"
    assert bond_duration.value is None
    assert "missing" in bond_duration.reason.lower()

    bond_conv = [m for m in result.metrics if m.name == "bond_convexity" and m.symbol == "BOND1"][0]
    assert bond_conv.status == "unavailable"


def test_engine_returns_traceability_metadata():
    req = RiskRequestInput(
        portfolio_id="p-trace",
        base_currency="USD",
        frequency="daily",
        confidence=0.99,
        horizon_days=10,
        monte_carlo_seed=1,
        monte_carlo_paths=1000,
        source="finnhub|yfinance",
        instruments=[InstrumentInput(symbol="AAPL", currency="USD", prices=PRICES, timestamps=["2024-01-01","2024-01-02","2024-01-03","2024-01-04","2024-01-05"])],
    )
    result = calculate_advanced_risk(req)
    assert result.methodology == "m4-quant-v1"
    assert result.data_window == ("2024-01-01T00:00:00+00:00", "2024-01-05T00:00:00+00:00")
    sharpe = [m for m in result.metrics if m.name == "sharpe_ratio"][0]
    assert sharpe.method == "excess_return_over_vol"
    assert sharpe.frequency == "daily"
    assert sharpe.currency == "USD"
    assert sharpe.data_source == "finnhub|yfinance"
    assert sharpe.annualization == "daily:252"
    assert len(sharpe.inputs_hash) == 64
    hvar = [m for m in result.metrics if m.name == "var_historical_99"][0]
    assert hvar.confidence == 0.99
    assert hvar.status == "ok"
