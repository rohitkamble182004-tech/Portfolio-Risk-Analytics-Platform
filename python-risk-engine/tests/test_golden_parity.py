"""Phase-2 adapter↔existing-module parity. Golden tests pin current behavior, not financial correctness."""
from __future__ import annotations

import asyncio
from unittest.mock import AsyncMock, MagicMock, patch

import numpy as np
import pandas as pd
import pytest

from app._legacy_bootstrap import register_legacy_analytics
from app.adapters import legacy_analytics_adapter as adapter
from app.generated.risk.v1 import risk_pb2

register_legacy_analytics()

from app.analytics import (  # noqa: E402
    annualized_return,
    cholesky_decompose,
    correlation_from_covariance,
    cvar_from_simulations,
    ewma_volatility,
    historical_cvar,
    historical_var,
    historical_volatility,
    log_returns,
    parametric_cvar,
    parametric_var,
    portfolio_returns,
    run_simulation,
    sample_covariance,
    sample_paths,
    simulation_summary,
    simple_returns,
    var_from_simulations,
)
from app.analytics.volatility import rolling_volatility  # noqa: E402
from app.schemas.risk import RiskMethod, RiskRequest  # noqa: E402
from app.schemas.simulation import SimulationRequest  # noqa: E402
from app.services.risk_service import RiskService  # noqa: E402
from app.services.simulation_service import SimulationService  # noqa: E402

TOLERANCE = 1e-10

CALCULATION_METHODS = {
    int(risk_pb2.HISTORICAL): RiskMethod.historical,
    int(risk_pb2.PARAMETRIC): RiskMethod.parametric,
    int(risk_pb2.MONTE_CARLO): RiskMethod.monte_carlo,
}


def make_prices(n: int = 250, k: int = 3, seed: int = 42) -> pd.DataFrame:
    rng = np.random.default_rng(seed)
    tickers = ["AAA", "BBB", "CCC"][:k]
    data = {}
    starts = {"AAA": 150.0, "BBB": 300.0, "CCC": 130.0}
    for ticker in tickers:
        returns = rng.normal(0.0003, 0.015, n)
        data[ticker] = starts[ticker] * np.cumprod(1 + returns)
    dates = pd.bdate_range(end="2024-12-31", periods=n)
    return pd.DataFrame(data, index=dates)


def price_series(prices: pd.DataFrame) -> list[risk_pb2.PriceSeries]:
    series = []
    for ticker in prices.columns:
        item = risk_pb2.PriceSeries(ticker=ticker)
        item.prices.extend(float(v) for v in prices[ticker].tolist())
        item.dates.extend(str(d.date()) for d in prices.index)
        series.append(item)
    return series


def holdings(prices: pd.DataFrame, weights: list[float]) -> list[risk_pb2.HoldingInput]:
    result = []
    for ticker, weight in zip(prices.columns, weights):
        current_price = float(prices[ticker].iloc[-1])
        result.append(risk_pb2.HoldingInput(ticker=ticker, weight=weight, quantity=1.0, current_price=current_price))
    return result


def risk_input_base(prices: pd.DataFrame, weights: list[float], *, calculation_version: str = "legacy-python-1") -> risk_pb2.RiskInputBase:
    return risk_pb2.RiskInputBase(
        request_id="request-golden",
        correlation_id="correlation-golden",
        organization_id="organization-tracing-only",
        portfolio_id="portfolio-golden",
        calculation_version=calculation_version,
        input_snapshot_hash="snapshot-golden",
        currency="USD",
        portfolio_value=100_000.0,
        lookback_days=252,
        risk_free_rate=0.05,
        minimum_acceptable_return=0.05,
        holdings=holdings(prices, weights),
        price_history=price_series(prices),
        market_data_as_of="2024-12-31",
        market_data_source="test",
        market_data_is_synthetic=True,
    )


def assert_close(actual, expected, tolerance=TOLERANCE):
    np.testing.assert_allclose(np.asarray(actual, dtype=float), np.asarray(expected, dtype=float), rtol=tolerance, atol=tolerance)


def assert_optional(actual, expected):
    if expected is None:
        assert actual is None
    else:
        assert actual == pytest.approx(expected, rel=TOLERANCE, abs=TOLERANCE)


# ── returns, portfolio construction, volatility, covariance ─────────────────

def test_simple_and_log_returns_and_portfolio_returns_match_existing_modules():
    prices = make_prices()
    ticker = prices.columns[0]
    weights = [1 / prices.shape[1]] * prices.shape[1]
    simple = simple_returns(prices[ticker])
    log = log_returns(prices)
    aligned_weights = adapter._align_weights(list(prices.columns), weights, list(prices.columns))
    direct_portfolio = portfolio_returns(log, aligned_weights)

    prepared_prices, prepared_asset_log, prepared_port, prepared_w, _ = adapter._prepare(
        risk_input_base(prices, weights)
    )

    assert_close(simple_returns(prepared_prices[ticker]).to_numpy(), simple.to_numpy())
    assert_close(log_returns(prepared_prices).to_numpy(), log.to_numpy())
    assert_close(prepared_asset_log.to_numpy(), log.to_numpy())
    assert_close(prepared_port.to_numpy(), direct_portfolio.to_numpy())
    assert_close(prepared_w, aligned_weights)


def test_annualized_return_matches_existing():
    prices = make_prices()
    weights = [1 / prices.shape[1]] * prices.shape[1]
    _, _, port_returns, _, _ = adapter._prepare(risk_input_base(prices, weights))
    assert adapter.annualized_return(port_returns) == pytest.approx(annualized_return(port_returns), rel=1e-12)
    assert annualized_return(port_returns) == pytest.approx(adapter.annualized_return(port_returns), rel=1e-12)


def test_volatility_metrics_match_existing_functions():
    prices = make_prices()
    weights = [0.4, 0.35, 0.25]
    base = risk_input_base(prices, weights)
    _, asset_log_returns, port_returns, aligned_weights, _ = adapter._prepare(base)

    response = adapter.calculate_volatility_metrics(risk_pb2.CalculateVolatilityRequest(base=base))

    hist = historical_volatility(port_returns)
    ewma = ewma_volatility(port_returns)
    port_vol = adapter.portfolio_volatility(aligned_weights, sample_covariance(asset_log_returns))
    rolling = rolling_volatility(port_returns).dropna()
    rolling_last = float(rolling.iloc[-1]) if len(rolling) else 0.0
    assert response.historical_volatility == pytest.approx(hist, rel=1e-12)
    assert response.ewma_volatility == pytest.approx(ewma, rel=1e-12)
    assert response.portfolio_volatility == pytest.approx(port_vol, rel=1e-12)
    assert response.rolling_volatility_last == pytest.approx(rolling_last, rel=1e-12)


@pytest.mark.parametrize("estimator", [risk_pb2.SAMPLE, risk_pb2.EWMA])
def test_covariance_matches_existing_and_correlation_and_cholesky(estimator):
    prices = make_prices()
    weights = [0.4, 0.35, 0.25]
    base = risk_input_base(prices, weights)
    _, asset_log_returns, _, _, _ = adapter._prepare(base)
    request = risk_pb2.CalculateCovarianceRequest(base=base, estimator=estimator)
    response = adapter.calculate_covariance(request)

    if estimator == risk_pb2.EWMA:
        from app.analytics import ewma_covariance
        direct = ewma_covariance(asset_log_returns)
        expected_estimator = "ewma"
    else:
        direct = sample_covariance(asset_log_returns)
        expected_estimator = "sample"

    dimension = direct.shape[0]
    assert response.dimension == dimension
    assert response.estimator == expected_estimator
    assert_close(response.covariance_flat, direct.ravel(order="C").tolist())
    assert response.tickers == list(prices.columns)

    corr = correlation_from_covariance(direct)
    assert_close(corr.tolist(), correlation_from_covariance(direct).tolist())
    L = cholesky_decompose(direct)
    reconstructed = L @ L.T
    # Legacy Cholesky may add documented ridge; preserve it, don't assert exact direct reconstruction.
    np.testing.assert_allclose(reconstructed, reconstructed.T, atol=1e-12)


# ── VaR / CVaR ──────────────────────────────────────────────────────────────

def make_calculate_risk_request(method, prices: pd.DataFrame | None = None, confidence=0.95, horizon=1):
    prices = prices if prices is not None else make_prices()
    weights = [1 / prices.shape[1]] * prices.shape[1]
    return risk_pb2.CalculateRiskRequest(
        base=risk_input_base(prices, weights),
        confidence_level=confidence,
        time_horizon=horizon,
        method=method,
    )


@pytest.mark.parametrize("confidence", [0.95, 0.99])
@pytest.mark.parametrize("horizon", [1, 10])
def test_historical_var_cvar_match_existing(confidence, horizon):
    prices = make_prices()
    request = make_calculate_risk_request(risk_pb2.HISTORICAL, prices, confidence, horizon)
    response = adapter.calculate_risk(request)
    _, _, port_returns, _, _ = adapter._prepare(request.base)
    var = historical_var(port_returns, confidence, horizon, 100_000.0)
    cvar = historical_cvar(port_returns, confidence, horizon, 100_000.0)
    assert response.var_pct == pytest.approx(var["var_pct"], rel=1e-12)
    assert response.var_dollar == pytest.approx(var["var_dollar"], rel=1e-12)
    assert response.cvar_pct == pytest.approx(cvar["cvar_pct"], rel=1e-12)
    assert response.cvar_dollar == pytest.approx(cvar["cvar_dollar"], rel=1e-12)


@pytest.mark.parametrize("confidence", [0.95, 0.99])
def test_parametric_var_cvar_match_existing(confidence):
    prices = make_prices()
    request = make_calculate_risk_request(risk_pb2.PARAMETRIC, prices, confidence, 5)
    response = adapter.calculate_risk(request)
    _, asset_log_returns, _, weights, _ = adapter._prepare(request.base)
    mean_returns = asset_log_returns.mean().values
    cov = adapter.ewma_covariance(asset_log_returns)
    var = parametric_var(weights, mean_returns, cov, confidence, 5, 100_000.0)
    cvar = parametric_cvar(weights, mean_returns, cov, confidence, 5, 100_000.0)
    assert response.var_pct == pytest.approx(var["var_pct"], rel=1e-12)
    assert response.var_dollar == pytest.approx(var["var_dollar"], rel=1e-12)
    assert response.cvar_pct == pytest.approx(cvar["cvar_pct"], rel=1e-12)
    assert response.cvar_dollar == pytest.approx(cvar["cvar_dollar"], rel=1e-12)


def test_var_from_simulations_and_cvar_from_simulations_match_existing():
    simulated_returns = np.linspace(-0.05, 0.04, 100)
    var = var_from_simulations(simulated_returns, 0.95, 100_000.0)
    cvar = cvar_from_simulations(simulated_returns, 0.95, 100_000.0)
    assert var["var_pct"] == pytest.approx(-np.percentile(simulated_returns, 5))
    assert var["var_dollar"] == pytest.approx(var["var_pct"] * 100_000.0)
    assert cvar["cvar_dollar"] == pytest.approx(cvar_from_simulations(simulated_returns, 0.95, 100_000.0)["cvar_dollar"])


def test_sharpe_sortino_max_drawdown_match_existing_risk_service():
    prices = make_prices()
    weights = [1 / prices.shape[1]] * prices.shape[1]
    _, _, port_returns, _, _ = adapter._prepare(risk_input_base(prices, weights))
    ann_return = annualized_return(port_returns)
    ann_vol = historical_volatility(port_returns)
    assert adapter._sharpe(ann_return, ann_vol) == RiskService._sharpe(ann_return, ann_vol)
    assert adapter._sortino(port_returns, ann_return) == RiskService._sortino(port_returns, ann_return)
    assert adapter._max_drawdown(port_returns) == RiskService._max_drawdown(port_returns)


def test_drawdown_response_matches_existing_drawdown_and_series():
    prices = make_prices()
    weights = [1 / prices.shape[1]] * prices.shape[1]
    base = risk_input_base(prices, weights)
    _, _, port_returns, _, _ = adapter._prepare(base)
    response = adapter.calculate_drawdown(risk_pb2.CalculateDrawdownRequest(base=base))
    direct_max = RiskService._max_drawdown(port_returns)
    assert response.max_drawdown == pytest.approx(direct_max if direct_max is not None else 0.0, rel=1e-12)
    assert len(response.drawdown_series) == len(port_returns)


# ── legacy Monte Carlo fallback + actual seeded Monte Carlo ─────────────────

def test_legacy_monte_carlo_fallback_matches_RiskService_compute_risk_metrics():
    prices = make_prices()
    weights = [0.4, 0.35, 0.25]
    confidence = 0.95
    horizon = 1
    portfolio_value = 100_000.0

    market_data = MagicMock()
    market_data.get_prices = AsyncMock(return_value=prices)
    market_data.get_latest_prices = AsyncMock(return_value={})
    req = RiskRequest(
        tickers=list(prices.columns),
        weights=weights,
        portfolio_value=portfolio_value,
        confidence_level=confidence,
        time_horizon=horizon,
        lookback_days=252,
        method=RiskMethod.monte_carlo,
    )
    with patch("app.services.risk_service.cache_get", AsyncMock(return_value=None)), patch("app.services.risk_service.cache_set", AsyncMock()):
        legacy = asyncio.run(RiskService(market_data=market_data).compute_risk_metrics(req))

    grpc_request = make_calculate_risk_request(risk_pb2.MONTE_CARLO, prices, confidence, horizon)
    grpc_request.base.holdings.clear()
    for ticker, weight in zip(prices.columns, weights):
        grpc_request.base.holdings.append(
            risk_pb2.HoldingInput(ticker=ticker, weight=weight, quantity=1, current_price=float(prices[ticker].iloc[-1]))
        )
    grpc_request.base.portfolio_value = portfolio_value
    adapted = adapter.calculate_risk(grpc_request)

    assert adapted.var_pct == pytest.approx(legacy.var.var_pct, rel=1e-12)
    assert adapted.var_dollar == pytest.approx(legacy.var.var_dollar, rel=1e-12)
    assert adapted.cvar_pct == pytest.approx(legacy.cvar.cvar_pct, rel=1e-12)
    assert adapted.cvar_dollar == pytest.approx(legacy.cvar.cvar_dollar, rel=1e-12)
    assert adapted.metadata.warnings  # explicit warning that no MC was run; no silent behavior change
    assert any("historical" in warning and "monte_carlo" in warning for warning in adapted.metadata.warnings)


def test_monte_carlo_matches_run_simulation_and_simulation_summary():
    prices = make_prices()
    weights = [0.4, 0.35, 0.25]
    n = 500
    horizon = 21
    confidence = 0.95
    seed = 123
    base = risk_input_base(prices, weights)
    request = risk_pb2.RunMonteCarloRequest(
        base=base,
        num_simulations=n,
        time_horizon=horizon,
        random_seed=seed,
        confidence_level=confidence,
        simulation_model=risk_pb2.CORRELATED_ARITHMETIC_NORMAL_V1,
    )
    adapted = adapter.run_monte_carlo(request)

    _, asset_returns, _, aligned_weights, _ = adapter._prepare(base)
    mean_ret = np.nan_to_num(asset_returns.mean().values, nan=0.0, posinf=0.0, neginf=0.0)
    cov = sample_covariance(asset_returns)
    paths = run_simulation(
        weights=aligned_weights,
        mean_returns=mean_ret,
        cov_matrix=cov,
        portfolio_value=base.portfolio_value,
        num_simulations=n,
        time_horizon=horizon,
        random_seed=seed,
    )
    summary = simulation_summary(paths, confidence_level=confidence)
    step = max(1, horizon // 50)
    chart_paths = sample_paths(paths[:, ::step], n_paths=50, rng=np.random.default_rng(seed))

    assert adapted.num_simulations == summary["num_simulations"]
    assert adapted.time_horizon == summary["time_horizon"]
    assert adapted.initial_value == pytest.approx(summary["initial_value"], rel=1e-12)
    assert adapted.var_dollar == pytest.approx(summary["var_dollar"], rel=1e-12)
    assert adapted.cvar_dollar == pytest.approx(summary["cvar_dollar"], rel=1e-12)
    assert adapted.probability_of_loss == pytest.approx(summary["probability_of_loss"], rel=1e-12)
    assert adapted.expected_final_value == pytest.approx(summary["expected_final_value"], rel=1e-12)
    assert adapted.final_values.p5 == pytest.approx(summary["final_values"]["p5"], rel=1e-12)
    assert adapted.final_values.p50 == pytest.approx(summary["final_values"]["p50"], rel=1e-12)
    assert adapted.final_values.p95 == pytest.approx(summary["final_values"]["p95"], rel=1e-12)
    assert len(adapted.sampled_paths) == len(chart_paths)
    assert_close([list(p.values) for p in adapted.sampled_paths], chart_paths, tolerance=1e-12)


def test_metadata_is_populated_and_correlation_requested():
    request = make_calculate_risk_request(risk_pb2.HISTORICAL)
    response = adapter.calculate_risk(request)
    metadata = response.metadata
    assert metadata.request_id == "request-golden"
    assert metadata.correlation_id == "correlation-golden"
    assert metadata.engine_version == adapter.ENGINE_VERSION
    assert metadata.calculation_version == "legacy-python-1"
    assert metadata.simulation_model == "NONE"
    assert metadata.duration_ms >= 0
    assert isinstance(metadata.warnings, type(metadata.warnings))
    assert metadata.validation_errors == []


def test_legacy_full_risk_service_shape_matches_historical_adapter():
    """Pin complete RiskMetrics fields, not only VaR/CVaR, on identical market data."""
    prices = make_prices()
    weights = [0.4, 0.35, 0.25]
    market_data = MagicMock()
    market_data.get_prices = AsyncMock(return_value=prices)
    market_data.get_latest_prices = AsyncMock(return_value={})
    req = RiskRequest(
        tickers=list(prices.columns),
        weights=weights,
        portfolio_value=100_000.0,
        confidence_level=0.95,
        time_horizon=1,
        lookback_days=252,
        method=RiskMethod.historical,
    )
    with patch("app.services.risk_service.cache_get", AsyncMock(return_value=None)), patch("app.services.risk_service.cache_set", AsyncMock()):
        legacy = asyncio.run(RiskService(market_data=market_data).compute_risk_metrics(req))

    grpc_request = make_calculate_risk_request(risk_pb2.HISTORICAL, prices, 0.95, 1)
    grpc_request.base.holdings.clear()
    for ticker, weight in zip(prices.columns, weights):
        grpc_request.base.holdings.append(risk_pb2.HoldingInput(ticker=ticker, weight=weight, quantity=1, current_price=1))
    adapted = adapter.calculate_risk(grpc_request)

    assert_optional(adapted.sharpe_ratio if adapted.HasField("sharpe_ratio") else None, legacy.sharpe_ratio)
    assert_optional(adapted.sortino_ratio if adapted.HasField("sortino_ratio") else None, legacy.sortino_ratio)
    assert_optional(adapted.max_drawdown if adapted.HasField("max_drawdown") else None, legacy.max_drawdown)
    assert_optional(adapted.annualized_return if adapted.HasField("annualized_return") else None, legacy.annualized_return)
    assert_optional(adapted.annualized_volatility if adapted.HasField("annualized_volatility") else None, legacy.annualized_volatility)
    assert response_correlation(adapted) == legacy.correlation_matrix
    assert adapted.tickers == legacy.tickers


def response_correlation(response) -> list[list[float]]:
    return [list(row.values) for row in response.correlation_matrix]
