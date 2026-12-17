from __future__ import annotations

import math

import pytest

from app.adapters.legacy_analytics_adapter import calculate_risk, run_monte_carlo
from app.generated.risk.v1 import risk_pb2
from app.validation.grpc_input_validator import InsufficientDataError, ValidationError


def valid_base() -> risk_pb2.RiskInputBase:
    base = risk_pb2.RiskInputBase(
        request_id="request-1",
        correlation_id="correlation-1",
        portfolio_id="portfolio-1",
        calculation_version="legacy-python-1",
        currency="USD",
        portfolio_value=100_000,
        lookback_days=252,
    )
    base.holdings.add(ticker="AAA", weight=1.0, quantity=1.0, current_price=100.0)
    base.price_history.add(ticker="AAA", prices=[100.0, 101.0, 102.0, 103.0])
    return base


def valid_risk_request() -> risk_pb2.CalculateRiskRequest:
    return risk_pb2.CalculateRiskRequest(
        base=valid_base(),
        confidence_level=0.95,
        time_horizon=1,
        method=risk_pb2.HISTORICAL,
    )


def valid_monte_carlo_request() -> risk_pb2.RunMonteCarloRequest:
    return risk_pb2.RunMonteCarloRequest(
        base=valid_base(),
        num_simulations=100,
        time_horizon=5,
        random_seed=0,
        confidence_level=0.95,
        simulation_model=risk_pb2.CORRELATED_ARITHMETIC_NORMAL_V1,
    )


@pytest.mark.parametrize("field", ["request_id", "correlation_id", "portfolio_id"])
def test_required_identifiers_are_non_empty(field):
    request = valid_risk_request()
    setattr(request.base, field, "")
    with pytest.raises(ValidationError):
        calculate_risk(request)


@pytest.mark.parametrize("value", [0, -1, float("nan"), float("inf"), float("-inf")])
def test_invalid_portfolio_value_rejected(value):
    request = valid_risk_request()
    request.base.portfolio_value = value
    with pytest.raises(ValidationError):
        calculate_risk(request)


@pytest.mark.parametrize("value", [0, 1, -0.1, 1.1, float("nan"), float("inf")])
def test_invalid_confidence_level_rejected(value):
    request = valid_risk_request()
    request.confidence_level = value
    with pytest.raises(ValidationError):
        calculate_risk(request)


@pytest.mark.parametrize("value", [0, -1, 1.5])
def test_invalid_time_horizon_rejected(value):
    request = valid_risk_request()
    try:
        request.time_horizon = value
    except TypeError:
        return  # protobuf int32 itself rejects fractional integer assignment
    with pytest.raises(ValidationError):
        calculate_risk(request)


@pytest.mark.parametrize("value", [0, -1, 1.5])
def test_invalid_lookback_days_rejected(value):
    request = valid_risk_request()
    try:
        request.base.lookback_days = value
    except TypeError:
        return  # protobuf int32 itself rejects fractional integer assignment
    with pytest.raises(ValidationError):
        calculate_risk(request)


def test_empty_holdings_rejected():
    request = valid_risk_request()
    request.base.holdings.clear()
    with pytest.raises(ValidationError, match="holdings"):
        calculate_risk(request)


def test_duplicate_tickers_rejected():
    request = valid_risk_request()
    request.base.holdings.add(ticker="AAA", weight=0.0)
    request.base.price_history.add(ticker="AAA", prices=[100, 101, 102, 103])
    with pytest.raises(ValidationError, match="unique"):
        calculate_risk(request)


def test_mismatched_price_history_lengths_rejected():
    request = valid_risk_request()
    request.base.holdings.add(ticker="BBB", weight=0.0, quantity=1.0, current_price=50.0)
    request.base.price_history.add(ticker="BBB", prices=[50.0, 51.0])
    with pytest.raises(ValidationError, match="matching lengths"):
        calculate_risk(request)


def test_non_finite_price_history_rejected():
    request = valid_risk_request()
    request.base.price_history[0].prices[1] = float("nan")
    with pytest.raises(ValidationError, match="finite"):
        calculate_risk(request)


def test_non_positive_price_history_rejected():
    request = valid_risk_request()
    request.base.price_history[0].prices[1] = 0
    with pytest.raises(ValidationError, match="positive"):
        calculate_risk(request)


def test_insufficient_observations_rejected():
    request = valid_risk_request()
    del request.base.price_history[0].prices[:]
    request.base.price_history[0].prices.append(100.0)
    with pytest.raises(InsufficientDataError):
        calculate_risk(request)


def test_finite_weights_required():
    request = valid_risk_request()
    request.base.holdings[0].weight = float("nan")
    with pytest.raises(ValidationError, match="finite"):
        calculate_risk(request)


def test_invalid_price_series_dates_rejected():
    request = valid_risk_request()
    request.base.price_history[0].dates.extend(["2024-01-01", "2024-01-02", "2024-01-03"])
    with pytest.raises(ValidationError, match="match.*prices length"):
        calculate_risk(request)


def test_positive_num_simulations_required():
    request = valid_monte_carlo_request()
    request.num_simulations = 0
    with pytest.raises(ValidationError, match="num_simulations"):
        run_monte_carlo(request)


def test_unsupported_simulation_model_rejected():
    request = valid_monte_carlo_request()
    request.simulation_model = risk_pb2.SIMULATION_MODEL_UNSPECIFIED
    with pytest.raises(ValidationError, match="simulation model"):
        run_monte_carlo(request)


def test_invalid_random_seed_rejected():
    request = valid_monte_carlo_request()
    request.random_seed = -1
    with pytest.raises(ValidationError, match="random_seed"):
        run_monte_carlo(request)


def test_seed_zero_is_valid_explicit_seed():
    request = valid_monte_carlo_request()
    assert request.HasField("random_seed")
    assert request.random_seed == 0
    # No validation error; execute because seed 0 must not mean “no seed.”
    response = run_monte_carlo(request)
    assert response.actual_random_seed == 0


def test_unspecified_risk_method_rejected():
    request = valid_risk_request()
    request.method = risk_pb2.RISK_METHOD_UNSPECIFIED
    with pytest.raises(ValidationError, match="method"):
        calculate_risk(request)
