from __future__ import annotations

import math
import time
from typing import Any

import numpy as np
import pandas as pd

from app._legacy_bootstrap import register_legacy_analytics

register_legacy_analytics()

# Existing, unmodified Python calculation modules. No formulas are reimplemented here.
from app.analytics import (  # noqa: E402
    annualized_return,
    cholesky_decompose,
    correlation_from_covariance,
    ewma_covariance,
    ewma_volatility,
    historical_cvar,
    historical_var,
    historical_volatility,
    log_returns,
    parametric_cvar,
    parametric_var,
    portfolio_returns,
    portfolio_volatility,
    run_simulation,
    sample_covariance,
    sample_paths,
    sanitize_numeric,
    simulation_summary,
    simple_returns,
)
from app.analytics.volatility import rolling_volatility  # noqa: E402
from app.generated.risk.v1 import risk_pb2  # noqa: E402
from app.validation.grpc_input_validator import (  # noqa: E402
    InsufficientDataError,
    ValidationError,
    validate_base_request,
    validate_covariance_matrix,
    validate_covariance_request,
    validate_drawdown_request,
    validate_monte_carlo_request,
    validate_risk_request,
)

ENGINE_VERSION = "1.0.0-phase2"
DEFAULT_CALCULATION_VERSION = "legacy-python-1"
SIMULATION_MODEL_CORRELATED_ARITHMETIC_NORMAL_V1 = "CORRELATED_ARITHMETIC_NORMAL_V1"
RISK_FREE_DAILY = 0.05 / 252   # preserve backend RiskService convention; no formula change
TRADING_DAYS_PER_YEAR = 252

# Re-export checks for contract tests without requiring callers to know internals.
_ = cholesky_decompose
_ = correlation_from_covariance
_ = log_returns
_ = simple_returns


def _clean(value: Any, default: Any = None) -> Any:
    """Use the existing sanitizer; invalid *inputs* are rejected earlier, not zeroed."""
    return sanitize_numeric(value, default=default)


def _finite(value: Any, default: float = 0.0) -> float:
    return float(sanitize_numeric(value, default=default))


def _metric(name: str, value: Any, unit: str) -> risk_pb2.MetricValue:
    return risk_pb2.MetricValue(name=name, value=_finite(value, 0.0), unit=unit)


def _metadata(base, started: float, *, simulation_model: str = "NONE", warnings=None, validation_errors=None) -> risk_pb2.CalculationMetadata:
    request_id = getattr(base, "request_id", "")
    correlation_id = getattr(base, "correlation_id", "")
    calculation_version = getattr(base, "calculation_version", "") or DEFAULT_CALCULATION_VERSION
    return risk_pb2.CalculationMetadata(
        request_id=request_id,
        correlation_id=correlation_id,
        engine_version=ENGINE_VERSION,
        calculation_version=calculation_version,
        simulation_model=simulation_model,
        duration_ms=max(0, int((time.perf_counter() - started) * 1000)),
        warnings=list(warnings or []),
        validation_errors=list(validation_errors or []),
    )


def _prices_dataframe(price_series) -> pd.DataFrame:
    """Build an oldest-to-newest complete numeric DataFrame; matching lengths were validated."""
    data: dict[str, list[float]] = {}
    for series in price_series:
        data[series.ticker] = [float(p) for p in series.prices]

    dates = None
    series_with_dates = [s for s in price_series if len(s.dates) > 0]
    if series_with_dates and len(series_with_dates) == len(price_series):
        first_dates = list(series_with_dates[0].dates)
        if all(list(s.dates) == first_dates for s in series_with_dates):
            dates = pd.to_datetime(first_dates)
    frame = pd.DataFrame(data, index=dates)
    frame.index = pd.to_datetime(frame.index) if dates is not None else frame.index
    frame.sort_index(inplace=True) if dates is not None else None
    return frame


def _requested_tickers_and_weights(base) -> tuple[list[str], list[float]]:
    tickers = [holding.ticker for holding in base.holdings]
    weights = [float(holding.weight) for holding in base.holdings]
    return tickers, weights


def _align_weights(
    requested: list[str],
    weights: list[float],
    found: list[str],
) -> np.ndarray:
    """Exact boundary mirror of legacy RiskService._align_weights; no formula change."""
    ticker_w = dict(zip(requested, weights))
    w = np.array([ticker_w.get(t, 0.0) for t in found])
    total = w.sum()
    if total <= 0:
        raise ValueError("No valid weights after ticker alignment")
    return w / total


def _sharpe(ann_return: float, ann_vol: float) -> float | None:
    """Existing RiskService._sharpe, byte-for-byte formula preserved."""
    if ann_vol == 0:
        return None
    risk_free_annual = RISK_FREE_DAILY * 252
    return round((ann_return - risk_free_annual) / ann_vol, 4)


def _sortino(port_returns: pd.Series, ann_return: float) -> float | None:
    """Existing RiskService._sortino, byte-for-byte formula preserved."""
    downside = port_returns[port_returns < 0]
    if len(downside) == 0:
        return None
    downside_std = float(downside.std() * np.sqrt(252))
    if downside_std == 0:
        return None
    return round((ann_return - RISK_FREE_DAILY * 252) / downside_std, 4)


def _max_drawdown(port_returns: pd.Series) -> float | None:
    """Existing RiskService._max_drawdown, byte-for-byte formula preserved."""
    if port_returns.empty:
        return None
    cum = (1 + port_returns).cumprod()
    rolling_max = cum.cummax()
    drawdown = (cum - rolling_max) / rolling_max
    dd = drawdown.min()
    if pd.isna(dd):
        return None
    if np.isinf(dd):
        return None
    return float(dd)


def _drawdown_series(port_returns: pd.Series) -> list[float]:
    """Return currently used drawdown series for output only; max_drawdown uses _max_drawdown."""
    if port_returns.empty:
        return []
    cum = (1 + port_returns).cumprod()
    rolling_max = cum.cummax()
    drawdown = (cum - rolling_max) / rolling_max
    return [_finite(v, 0.0) for v in drawdown.tolist()]


def _prepare(base):
    prices = _prices_dataframe(base.price_history)
    requested_tickers, requested_weights = _requested_tickers_and_weights(base)
    tickers_found = list(prices.columns)
    weights = _align_weights(requested_tickers, requested_weights, tickers_found)
    asset_log_returns = log_returns(prices)
    if len(asset_log_returns) < 1:
        raise InsufficientDataError("insufficient observations after return construction")
    port_ret = portfolio_returns(asset_log_returns, weights)
    return prices, asset_log_returns, port_ret, weights, tickers_found


def calculate_risk(request) -> risk_pb2.CalculateRiskResponse:
    """Preserve backend RiskService.compute_risk_metrics() numeric pipeline for supplied prices."""
    validate_risk_request(request)
    started = time.perf_counter()
    base = request.base
    _, asset_log_returns, port_ret, weights, tickers_found = _prepare(base)

    method = int(request.method)
    confidence_level = float(request.confidence_level)
    time_horizon = int(request.time_horizon)
    portfolio_value = float(base.portfolio_value)
    is_parametric = method == int(risk_pb2.PARAMETRIC)

    cov = ewma_covariance(asset_log_returns) if is_parametric else sample_covariance(asset_log_returns)
    validate_covariance_matrix(np.asarray(cov, dtype=float))

    if is_parametric:
        mean_returns = asset_log_returns.mean().values
        var_data = parametric_var(
            weights, mean_returns, cov, confidence_level, time_horizon, portfolio_value
        )
        cvar_data = parametric_cvar(
            weights, mean_returns, cov, confidence_level, time_horizon, portfolio_value
        )
    else:
        # Current RiskService sends HISTORICAL for method=historical AND method=monte_carlo.
        var_data = historical_var(port_ret, confidence_level, time_horizon, portfolio_value)
        cvar_data = historical_cvar(port_ret, confidence_level, time_horizon, portfolio_value)

    ann_return = annualized_return(port_ret)
    ann_vol = historical_volatility(port_ret)
    sharpe = _sharpe(ann_return, ann_vol)
    sortino = _sortino(port_ret, ann_return)
    max_dd = _max_drawdown(port_ret)
    corr = correlation_from_covariance(cov).tolist()

    var_pct = _clean(var_data["var_pct"], default=0.0)
    var_dollar = _clean(var_data["var_dollar"], default=0.0)
    cvar_pct = _clean(cvar_data["cvar_pct"], default=0.0)
    cvar_dollar = _clean(cvar_data["cvar_dollar"], default=0.0)
    annualized_return_value = _clean(ann_return)
    annualized_volatility_value = _clean(ann_vol)
    sharpe_value = _clean(sharpe)
    sortino_value = _clean(sortino)
    max_drawdown_value = _clean(max_dd)
    correlation_value = _clean(corr, default=0.0)

    warnings: list[str] = []
    if method == int(risk_pb2.MONTE_CARLO):
        warnings.append(
            "method=monte_carlo preserves legacy fallback: historical VaR/CVaR; no Monte Carlo VaR was run."
        )
    if base.market_data_is_synthetic:
        warnings.append("market_data_is_synthetic=true; outputs are based on synthetic data")
    requested_tickers, _ = _requested_tickers_and_weights(base)
    missing_tickers = [t for t in requested_tickers if t not in tickers_found]
    if missing_tickers:
        warnings.append("unmatched holding tickers were excluded and remaining weights re-normalized: " + ",".join(missing_tickers))

    metrics = [
        _metric("var_pct", var_pct, "fraction"),
        _metric("var_dollar", var_dollar, "currency"),
        _metric("cvar_pct", cvar_pct, "fraction"),
        _metric("cvar_dollar", cvar_dollar, "currency"),
    ]
    if sharpe_value is not None:
        metrics.append(_metric("sharpe_ratio", sharpe_value, "ratio"))
    if sortino_value is not None:
        metrics.append(_metric("sortino_ratio", sortino_value, "ratio"))
    if max_drawdown_value is not None:
        metrics.append(_metric("max_drawdown", max_drawdown_value, "fraction"))
    response = risk_pb2.CalculateRiskResponse(
        metadata=_metadata(base, started, warnings=warnings),
        metrics=metrics,
        var_pct=_finite(var_pct),
        var_dollar=_finite(var_dollar),
        cvar_pct=_finite(cvar_pct),
        cvar_dollar=_finite(cvar_dollar),
        tickers=tickers_found,
    )
    response.correlation_matrix.clear()
    for row in correlation_value:
        response.correlation_matrix.add(values=[_finite(v) for v in row])
    if annualized_return_value is not None:
        response.annualized_return = float(annualized_return_value)
    if annualized_volatility_value is not None:
        response.annualized_volatility = float(annualized_volatility_value)
    if sharpe_value is not None:
        response.sharpe_ratio = float(sharpe_value)
    if sortino_value is not None:
        response.sortino_ratio = float(sortino_value)
    if max_drawdown_value is not None:
        response.max_drawdown = float(max_drawdown_value)
    return response


def run_monte_carlo(request) -> risk_pb2.RunMonteCarloResponse:
    """Call existing run_simulation + simulation_summary + sample_paths unchanged."""
    validate_monte_carlo_request(request)
    started = time.perf_counter()
    base = request.base
    _, asset_log_returns, _, weights, _ = _prepare(base)

    mean_ret = np.nan_to_num(
        asset_log_returns.mean().values,
        nan=0.0,
        posinf=0.0,
        neginf=0.0,
    )
    cov = sample_covariance(asset_log_returns)
    validate_covariance_matrix(cov)

    if request.HasField("random_seed"):
        actual_seed = int(request.random_seed)
    else:
        # Generate a reproducible recorded seed for THIS run; not read from cache.
        actual_seed = int(np.random.SeedSequence().entropy % 2_147_483_647)

    num_simulations = int(request.num_simulations)
    time_horizon = int(request.time_horizon)
    portfolio_value = float(base.portfolio_value)
    confidence_level = float(request.confidence_level)

    paths = run_simulation(
        weights=weights,
        mean_returns=mean_ret,
        cov_matrix=cov,
        portfolio_value=portfolio_value,
        num_simulations=num_simulations,
        time_horizon=time_horizon,
        random_seed=actual_seed,
    )
    summary = simulation_summary(paths, confidence_level=confidence_level)

    step = max(1, time_horizon // 50)
    downsampled = paths[:, ::step]
    chart_paths = sample_paths(
        downsampled,
        n_paths=50,
        rng=np.random.default_rng(actual_seed),
    )

    final_values = _clean(summary["final_values"], default=0.0)
    warnings: list[str] = ["simulation_model=CORRELATED_ARITHMETIC_NORMAL_V1; not conventional lognormal GBM"]
    if base.market_data_is_synthetic:
        warnings.append("market_data_is_synthetic=true; outputs are based on synthetic data")

    response = risk_pb2.RunMonteCarloResponse(
        metadata=_metadata(
            base,
            started,
            simulation_model=SIMULATION_MODEL_CORRELATED_ARITHMETIC_NORMAL_V1,
            warnings=warnings,
        ),
        final_values=risk_pb2.PercentileSet(
            p5=_finite(final_values["p5"]),
            p10=_finite(final_values["p10"]),
            p25=_finite(final_values["p25"]),
            p50=_finite(final_values["p50"]),
            p75=_finite(final_values["p75"]),
            p90=_finite(final_values["p90"]),
            p95=_finite(final_values["p95"]),
        ),
        var_dollar=_finite(summary["var_dollar"]),
        cvar_dollar=_finite(summary["cvar_dollar"]),
        probability_of_loss=_finite(summary["probability_of_loss"]),
        expected_final_value=_finite(summary["expected_final_value"]),
        actual_random_seed=actual_seed,
        initial_value=_finite(summary["initial_value"]),
        num_simulations=int(summary["num_simulations"]),
        time_horizon=int(summary["time_horizon"]),
    )
    response.sampled_paths.clear()
    cleaned_paths = _clean(chart_paths, default=0.0)
    for path in cleaned_paths:
        response.sampled_paths.add(values=[_finite(v) for v in path])
    return response


def calculate_volatility_metrics(request) -> risk_pb2.CalculateVolatilityResponse:
    """Call existing volatility functions without changing sample + annualization behavior."""
    validate_base_request(request.base)
    started = time.perf_counter()
    base = request.base
    _, asset_log_returns, port_ret, weights, _ = _prepare(base)

    hist = historical_volatility(port_ret)
    ewma = ewma_volatility(port_ret)
    cov = sample_covariance(asset_log_returns)
    validate_covariance_matrix(cov)
    port_vol = portfolio_volatility(weights, cov)
    rolling = rolling_volatility(port_ret).dropna()
    rolling_last = float(rolling.iloc[-1]) if len(rolling) else 0.0

    values = {
        "historical_volatility": _clean(hist, default=0.0),
        "ewma_volatility": _clean(ewma, default=0.0),
        "portfolio_volatility": _clean(port_vol, default=0.0),
        "rolling_volatility_last": _clean(rolling_last, default=0.0),
    }
    metrics = [_metric(name, value, "fraction") for name, value in values.items()]
    return risk_pb2.CalculateVolatilityResponse(
        metadata=_metadata(base, started),
        metrics=metrics,
        historical_volatility=_finite(values["historical_volatility"]),
        ewma_volatility=_finite(values["ewma_volatility"]),
        portfolio_volatility=_finite(values["portfolio_volatility"]),
        rolling_volatility_last=_finite(values["rolling_volatility_last"]),
    )


def calculate_covariance(request) -> risk_pb2.CalculateCovarianceResponse:
    """Call existing sample_covariance or ewma_covariance; flat output is row-major."""
    validate_covariance_request(request)
    started = time.perf_counter()
    base = request.base
    prices = _prices_dataframe(base.price_history)
    tickers = list(prices.columns)
    asset_log_returns = log_returns(prices)
    if len(asset_log_returns) < 1:
        raise InsufficientDataError("insufficient observations after return construction")

    estimator_value = int(request.estimator)
    if estimator_value == int(risk_pb2.EWMA):
        matrix = ewma_covariance(asset_log_returns)
        estimator = "ewma"
    else:
        matrix = sample_covariance(asset_log_returns)
        estimator = "sample"

    matrix = np.asarray(matrix, dtype=float)
    validate_covariance_matrix(matrix)
    dimension = matrix.shape[0]
    return risk_pb2.CalculateCovarianceResponse(
        metadata=_metadata(base, started),
        covariance_flat=[_finite(v) for v in matrix.ravel(order="C").tolist()],
        dimension=dimension,
        tickers=tickers,
        estimator=estimator,
    )


def calculate_drawdown(request) -> risk_pb2.CalculateDrawdownResponse:
    """Call existing _max_drawdown logic on existing log-return pipeline; known issues preserved."""
    validate_drawdown_request(request)
    started = time.perf_counter()
    base = request.base
    _, _, port_ret, _, _ = _prepare(base)
    max_drawdown_value = _max_drawdown(port_ret)
    drawdown_series = _drawdown_series(port_ret)
    return risk_pb2.CalculateDrawdownResponse(
        metadata=_metadata(base, started),
        max_drawdown=_finite(max_drawdown_value, 0.0),
        drawdown_series=drawdown_series,
    )


__all__ = [
    "ENGINE_VERSION",
    "DEFAULT_CALCULATION_VERSION",
    "SIMULATION_MODEL_CORRELATED_ARITHMETIC_NORMAL_V1",
    "ValidationError",
    "InsufficientDataError",
    "calculate_risk",
    "run_monte_carlo",
    "calculate_volatility_metrics",
    "calculate_covariance",
    "calculate_drawdown",
]

# ----------------------------- M4 advanced risk --------------------------------

def _detail_map_to_dict(detail_map) -> dict:
    try:
        return {str(k): str(v) for k, v in detail_map.items()}
    except Exception:
        return {}


def calculate_advanced_risk(request) -> risk_pb2.AdvancedRiskResponse:
    """M4 authoritative advanced risk calculation. No legacy formula reuse here."""
    from app.quant.engine import calculate_advanced_risk as _calc
    from app.quant.errors import InsufficientDataError as _Insufficient, QuantValidationError as _Invalid
    from app.quant.models import InstrumentInput, RiskRequestInput

    if not request.portfolio_id:
        raise ValidationError("portfolio_id is required")
    if not request.base_currency:
        raise ValidationError("base_currency is required")
    if not request.instruments:
        raise ValidationError("instruments is required")
    if request.confidence <= 0 or request.confidence >= 1:
        raise ValidationError("confidence must be in (0,1)")
    if request.horizon_days < 0:
        raise ValidationError("horizon_days must be >= 0")

    instruments = []
    for inst in request.instruments:
        instruments.append(InstrumentInput(
            symbol=inst.symbol,
            currency=inst.currency or request.base_currency,
            timestamps=tuple(inst.timestamps),
            prices=tuple(float(p) for p in inst.prices),
            asset_class=inst.asset_class or "EQUITY",
            frequency=inst.frequency or (request.frequency or "daily"),
            adjustment_type=inst.adjustment_type or "NONE",
            fx_to_base=tuple(float(x) for x in inst.fx_to_base),
            detail=_detail_map_to_dict(inst.detail),
        ))

    seed = request.monte_carlo_seed if request.HasField("monte_carlo_seed") else 42
    req = RiskRequestInput(
        portfolio_id=request.portfolio_id,
        instruments=tuple(instruments),
        base_currency=request.base_currency,
        window=request.window or "MAX",
        frequency=request.frequency or "daily",
        confidence=float(request.confidence or 0.95),
        horizon_days=int(request.horizon_days or 1),
        benchmark=request.benchmark or "",
        risk_free_rate=float(request.risk_free_rate),
        missing_data_policy=request.missing_data_policy or "REJECT",
        monte_carlo_seed=seed,
        monte_carlo_paths=int(request.monte_carlo_paths or 10000),
        source=request.data_source or "unspecified",
        methodology=request.methodology or "m4-quant-v1",
    )

    try:
        result = _calc(req)
    except _Invalid as exc:
        raise ValidationError(str(exc)) from exc
    except _Insufficient as exc:
        raise InsufficientDataError(str(exc)) from exc

    response = risk_pb2.AdvancedRiskResponse(
        methodology=result.methodology,
        data_window_start=result.data_window[0],
        data_window_end=result.data_window[1],
        source=result.source,
        correlation_id=request.correlation_id,
        request_id=request.request_id,
    )
    response.warnings.extend(result.warnings)
    for m in result.metrics:
        mv = risk_pb2.AdvancedMetricValue(
            name=m.name,
            method=m.method,
            unit=m.unit,
            inputs_hash=m.inputs_hash,
            data_window_start=m.data_window[0],
            data_window_end=m.data_window[1],
            frequency=m.frequency,
            currency=m.currency,
            annualization=m.annualization,
            data_source=m.data_source,
            status=m.status,
            reason=m.reason,
            asset_class=m.asset_class,
            symbol=m.symbol,
        )
        if m.value is not None and math.isfinite(float(m.value)):
            mv.value = float(m.value)
        if m.confidence is not None:
            mv.confidence = float(m.confidence)
        response.metrics.append(mv)
    return response
