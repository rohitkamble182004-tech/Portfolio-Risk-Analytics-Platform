from __future__ import annotations

import math
from collections.abc import Iterable

import numpy as np


class ValidationError(ValueError):
    """Invalid client input; maps to grpc.INVALID_ARGUMENT."""


class InsufficientDataError(ValueError):
    """Valid request shape but insufficient observations; maps to FAILED_PRECONDITION."""


class UnsupportedOperationError(ValueError):
    """Requested calculation is not supported in this phase."""


def require_non_empty(value: str, field_name: str) -> None:
    if value is None or value.strip() == "":
        raise ValidationError(f"{field_name} is required")


def require_finite(value: float, field_name: str) -> None:
    if value is None or not math.isfinite(float(value)):
        raise ValidationError(f"{field_name} must be finite")


def require_positive_finite(value: float, field_name: str) -> None:
    require_finite(value, field_name)
    if float(value) <= 0:
        raise ValidationError(f"{field_name} must be greater than 0")


def require_confidence_level(value: float) -> None:
    require_finite(value, "confidence_level")
    if not 0.0 < float(value) < 1.0:
        raise ValidationError("confidence_level must be strictly between 0 and 1")


def require_positive_int(value: int, field_name: str) -> None:
    if isinstance(value, bool) or int(value) != value or int(value) <= 0:
        raise ValidationError(f"{field_name} must be a positive integer")


def require_unique(values: Iterable[str], field_name: str) -> None:
    items = list(values)
    normalized = [item.strip().upper() for item in items]
    if len(normalized) != len(set(normalized)):
        raise ValidationError(f"{field_name} must contain unique tickers")


def require_finite_array(values: Iterable[float], field_name: str) -> None:
    for index, value in enumerate(values):
        require_finite(value, f"{field_name}[{index}]")


def validate_base_request(base, *, require_price_history: bool = True) -> None:
    """Validate shared risk.v1.RiskInputBase without mutating it."""
    require_non_empty(base.request_id, "request_id")
    require_non_empty(base.correlation_id, "correlation_id")
    require_non_empty(base.portfolio_id, "portfolio_id")
    require_positive_finite(base.portfolio_value, "portfolio_value")
    require_positive_int(base.lookback_days, "lookback_days")
    require_finite(base.risk_free_rate, "risk_free_rate")
    require_finite(base.minimum_acceptable_return, "minimum_acceptable_return")

    if len(base.holdings) == 0:
        raise ValidationError("holdings must not be empty")

    holding_tickers: list[str] = []
    for index, holding in enumerate(base.holdings):
        require_non_empty(holding.ticker, f"holdings[{index}].ticker")
        require_finite(holding.weight, f"holdings[{index}].weight")
        require_finite(holding.quantity, f"holdings[{index}].quantity")
        require_finite(holding.current_price, f"holdings[{index}].current_price")
        holding_tickers.append(holding.ticker)
    require_unique(holding_tickers, "holdings")

    if not require_price_history:
        return

    if len(base.price_history) == 0:
        raise InsufficientDataError("price_history must not be empty")

    price_tickers: list[str] = []
    price_lengths: list[int] = []
    for series_index, series in enumerate(base.price_history):
        require_non_empty(series.ticker, f"price_history[{series_index}].ticker")
        price_tickers.append(series.ticker)
        prices = list(series.prices)
        price_lengths.append(len(prices))
        if len(prices) < 2:
            raise InsufficientDataError(
                f"price_history[{series_index}] requires at least two observations"
            )
        require_finite_array(prices, f"price_history[{series_index}].prices")
        if any(float(price) <= 0 for price in prices):
            raise ValidationError(f"price_history[{series_index}].prices must be positive")
        if len(series.dates) > 0:
            if len(series.dates) != len(prices):
                raise ValidationError(
                    f"price_history[{series_index}].dates length must match prices length"
                )
            for date_index, date_value in enumerate(series.dates):
                require_non_empty(date_value, f"price_history[{series_index}].dates[{date_index}]")
    require_unique(price_tickers, "price_history")

    if len(set(price_lengths)) != 1:
        raise ValidationError("all price histories must have matching lengths")

    if price_lengths[0] < 2:
        raise InsufficientDataError("insufficient observations for calculation")


def validate_risk_request(request) -> None:
    validate_base_request(request.base)
    require_confidence_level(request.confidence_level)
    require_positive_int(request.time_horizon, "time_horizon")
    if request.method == 0:
        raise ValidationError("method must not be RISK_METHOD_UNSPECIFIED")
    if int(request.method) not in (1, 2, 3):
        raise ValidationError("unsupported risk method")


def validate_monte_carlo_request(request) -> None:
    validate_base_request(request.base)
    require_confidence_level(request.confidence_level)
    require_positive_int(request.time_horizon, "time_horizon")
    require_positive_int(request.num_simulations, "num_simulations")
    if request.simulation_model != 1:
        raise ValidationError("unsupported simulation model; only CORRELATED_ARITHMETIC_NORMAL_V1 is supported")
    if request.HasField("random_seed"):
        if int(request.random_seed) < 0:
            raise ValidationError("random_seed must be non-negative when provided")
        if int(request.random_seed) > 2_147_483_647:
            raise ValidationError("random_seed must fit in int32 when provided")


def validate_covariance_request(request) -> None:
    validate_base_request(request.base)
    if int(request.estimator) not in (1, 2):
        raise ValidationError("unsupported covariance estimator")


def validate_drawdown_request(request) -> None:
    validate_base_request(request.base)


def validate_covariance_matrix(cov_matrix: np.ndarray) -> None:
    """Validate matrix shape/finiteness/symmetry; legacy Cholesky regularization remains unchanged."""
    if cov_matrix.ndim != 2 or cov_matrix.shape[0] != cov_matrix.shape[1]:
        raise ValidationError("covariance matrix must be square")
    if cov_matrix.shape[0] == 0:
        raise ValidationError("covariance matrix must not be empty")
    if not np.all(np.isfinite(cov_matrix)):
        raise ValidationError("covariance matrix entries must be finite")
    if not np.allclose(cov_matrix, cov_matrix.T, rtol=1e-9, atol=1e-12):
        raise ValidationError("covariance matrix must be symmetric")


def validate_insufficient_data(condition: bool, message: str) -> None:
    if condition:
        raise InsufficientDataError(message)
