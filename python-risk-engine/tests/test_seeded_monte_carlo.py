from __future__ import annotations

import numpy as np

from app.adapters.legacy_analytics_adapter import run_monte_carlo
from app.generated.risk.v1 import risk_pb2


def make_request(seed: int | None = None) -> risk_pb2.RunMonteCarloRequest:
    base = risk_pb2.RiskInputBase(
        request_id="mc-request",
        correlation_id="mc-correlation",
        organization_id="mc-organization-tracing-only",
        portfolio_id="mc-portfolio",
        calculation_version="legacy-python-1",
        currency="USD",
        portfolio_value=100_000,
        lookback_days=252,
    )
    base.holdings.add(ticker="AAA", weight=0.6, quantity=1, current_price=100)
    base.holdings.add(ticker="BBB", weight=0.4, quantity=1, current_price=100)
    base.price_history.add(ticker="AAA", prices=list(100 * np.cumprod(1 + np.random.default_rng(1).normal(0.0003, 0.01, 50))))
    base.price_history.add(ticker="BBB", prices=list(100 * np.cumprod(1 + np.random.default_rng(2).normal(0.0003, 0.01, 50))))
    request = risk_pb2.RunMonteCarloRequest(
        base=base,
        num_simulations=250,
        time_horizon=30,
        confidence_level=0.95,
        simulation_model=risk_pb2.CORRELATED_ARITHMETIC_NORMAL_V1,
    )
    if seed is not None:
        request.random_seed = seed
    return request


def summary_fields(response):
    return {
        "final_values": response.final_values,
        "var_dollar": response.var_dollar,
        "cvar_dollar": response.cvar_dollar,
        "probability_of_loss": response.probability_of_loss,
        "expected_final_value": response.expected_final_value,
        "sampled_paths": [list(path.values) for path in response.sampled_paths],
    }


def test_same_seed_produces_identical_paths_and_summary_metrics():
    first = run_monte_carlo(make_request(seed=42))
    second = run_monte_carlo(make_request(seed=42))
    assert first.actual_random_seed == second.actual_random_seed == 42
    assert summary_fields(first) == summary_fields(second)


def test_different_seed_produces_different_paths():
    first = run_monte_carlo(make_request(seed=1))
    second = run_monte_carlo(make_request(seed=2))
    assert first.actual_random_seed == 1
    assert second.actual_random_seed == 2
    assert [list(p.values) for p in first.sampled_paths] != [list(p.values) for p in second.sampled_paths]
    assert first.var_dollar != second.var_dollar or first.expected_final_value != second.expected_final_value


def test_actual_seed_used_is_returned():
    response = run_monte_carlo(make_request(seed=12345))
    assert response.actual_random_seed == 12345


def test_seed_zero_is_treated_as_valid_explicit_seed():
    request = make_request(seed=0)
    assert request.HasField("random_seed")
    assert request.random_seed == 0
    first = run_monte_carlo(request)
    second = run_monte_carlo(make_request(seed=0))
    assert first.actual_random_seed == second.actual_random_seed == 0
    assert summary_fields(first) == summary_fields(second)
    assert summary_fields(first) != summary_fields(run_monte_carlo(make_request(seed=1)))


def test_no_seed_generates_and_returns_actual_seed():
    request = make_request(seed=None)
    assert not request.HasField("random_seed")
    first = run_monte_carlo(request)
    second = run_monte_carlo(make_request(seed=None))
    assert first.actual_random_seed >= 0
    assert first.actual_random_seed != second.actual_random_seed  # overwhelmingly likely; policy is independently generated
    assert summary_fields(first) != summary_fields(second)
