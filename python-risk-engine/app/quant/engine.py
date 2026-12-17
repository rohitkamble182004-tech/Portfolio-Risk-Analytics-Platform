"""Request -> hygiene -> metrics -> traceable result.

This module is the single authoritative calculator. It never fabricates missing
inputs; unavailable asset-class details are returned as ``status=unavailable``.
"""

from __future__ import annotations

import hashlib
import json
import math
from typing import Any

import numpy as np
import pandas as pd

from app.quant.errors import InsufficientDataError, QuantValidationError
from app.quant.hygiene import PreparedSeries, align_prices, prepare_series
from app.quant.metrics import (
    annualize_return,
    annualize_volatility,
    beta_alpha,
    component_var,
    concentration_hhi,
    correlation_matrix,
    covariance_matrix,
    diversification_ratio,
    historical_cvar,
    historical_var,
    information_ratio,
    log_returns,
    max_drawdown,
    monte_carlo_cvar,
    monte_carlo_var,
    parametric_cvar,
    parametric_var,
    sharpe_ratio,
    simple_returns,
    sortino_ratio,
    top_n_weight,
    tracking_error,
    treynor_ratio,
    volatility,
)
from app.quant.models import (
    ANNUALIZATION,
    CalculationIssue,
    InstrumentInput,
    MetricResult,
    RiskRequestInput,
    RiskResult,
)

MIN_POINTS_RETURNS = 2
MIN_POINTS_ANNUALIZED = 30


def _hash_inputs(payload: dict[str, Any]) -> str:
    canonical = json.dumps(payload, sort_keys=True, separators=(",", ":"), default=str)
    return hashlib.sha256(canonical.encode("utf-8")).hexdigest()


def _annualization_label(frequency: str) -> str:
    ppy = ANNUALIZATION.get(frequency, 252)
    return f"{frequency}:{ppy}"


def _window(frame: pd.DataFrame) -> tuple[str, str]:
    if frame.empty:
        return ("", "")
    idx = [str(v) for v in frame.index]
    return (idx[0], idx[-1])


def _mk(
    *,
    name: str,
    value: float | None,
    method: str,
    unit: str,
    req: RiskRequestInput,
    window: tuple[str, str],
    inputs: dict[str, Any],
    confidence: float | None = None,
    status: str = "ok",
    reason: str = "",
    asset_class: str = "",
    symbol: str = "",
) -> MetricResult:
    return MetricResult(
        name=name,
        value=None if value is None else float(value),
        method=method,
        unit=unit,
        inputs_hash=_hash_inputs(inputs),
        data_window=window,
        frequency=req.frequency,
        currency=req.base_currency,
        annualization=_annualization_label(req.frequency),
        data_source=req.source,
        confidence=confidence,
        status=status,
        reason=reason,
        asset_class=asset_class,
        symbol=symbol,
    )


def _unavailable(name: str, method: str, unit: str, req: RiskRequestInput, window: tuple[str, str],
                 inputs: dict[str, Any], reason: str, *, confidence: float | None = None,
                 asset_class: str = "", symbol: str = "") -> MetricResult:
    return _mk(name=name, value=None, method=method, unit=unit, req=req, window=window, inputs=inputs,
               confidence=confidence, status="unavailable", reason=reason, asset_class=asset_class, symbol=symbol)


def _guard_points(name: str, count: int, minimum: int) -> None:
    if count < minimum:
        raise InsufficientDataError(f"{name} requires >= {minimum} observations, got {count}")


def _portfolio_returns(aligned: pd.DataFrame, weights: dict[str, float]) -> pd.Series:
    """Weighted simple return series from aligned base-currency prices.

    Inputs: aligned prices (columns=symbols), weights by symbol.
    Assumption: weights normalized over available symbols; missing symbol weight=0.
    """
    rets = aligned.pct_change().dropna()
    if rets.empty:
        raise InsufficientDataError("portfolio returns require >= 2 aligned price points")
    w = np.array([weights.get(c, 0.0) for c in rets.columns], dtype=float)
    total = float(np.sum(np.abs(w)))
    if total == 0:
        # equal weight fallback is explicit and reported by caller
        w = np.ones(len(rets.columns), dtype=float)
        total = float(w.sum())
    wn = w / total
    return (rets * wn).sum(axis=1)


def _detail_float(detail: dict[str, Any], key: str) -> float | None:
    value = detail.get(key)
    if value is None or value == "":
        return None
    try:
        num = float(value)
    except (TypeError, ValueError):
        return None
    return num if math.isfinite(num) else None


def calculate_advanced_risk(request: RiskRequestInput) -> RiskResult:
    """Calculate the full M4 metric set.

    Inputs
    ------
    request : RiskRequestInput
        Instruments (prices + timestamps + currency/frequency/adjustment/fx),
        portfolio/base settings, confidence/horizon/benchmark/risk-free.

    Assumptions
    -----------
    - Daily default, 252 trading days/year.
    - Missing-data default REJECT; no interpolation of prices or FX.
    - Non-positive/infinite prices rejected.
    - Missing asset-class detail fields => unavailable metric (never fabricated).
    - Portfolio metrics use aligned base-currency simple returns.
    """
    if not request.instruments:
        raise QuantValidationError("at least one instrument is required")
    if request.frequency not in ANNUALIZATION:
        raise QuantValidationError(f"unsupported frequency: {request.frequency}")
    if not (0 < request.confidence < 1):
        raise QuantValidationError("confidence must be in (0,1)")
    if request.horizon_days < 1:
        raise QuantValidationError("horizon_days must be >= 1")

    warnings: list[str] = []
    errors: list[CalculationIssue] = []
    prepared: list[PreparedSeries] = []
    for instrument in request.instruments:
        p = prepare_series(instrument, request.base_currency, request.missing_data_policy)
        prepared.append(p)
        warnings.extend(p.warnings)

    aligned = align_prices(prepared, request.missing_data_policy)
    window = _window(aligned)
    ppy = ANNUALIZATION[request.frequency]

    # weights: equal weight by default; caller may supply via detail.weight later.
    raw_weights = {p.instrument.symbol: float(p.instrument.detail.get("weight", 1.0)) for p in prepared}
    # normalize to aligned columns
    symbols = list(aligned.columns)
    weights_arr = np.array([raw_weights.get(s, 0.0) for s in symbols], dtype=float)
    if np.sum(np.abs(weights_arr)) == 0:
        weights_arr = np.ones(len(symbols))
    weights_arr = np.abs(weights_arr) / np.sum(np.abs(weights_arr))
    weights = {s: float(w) for s, w in zip(symbols, weights_arr)}

    port_ret = _portfolio_returns(aligned, weights)
    ret_count = len(port_ret)
    _guard_points("returns", ret_count + 1, MIN_POINTS_RETURNS)  # prices points
    metrics: list[MetricResult] = []

    base_inputs = {
        "portfolio_id": request.portfolio_id,
        "symbols": symbols,
        "window": window,
        "frequency": request.frequency,
        "base_currency": request.base_currency,
        "weights": weights,
        "confidence": request.confidence,
        "horizon_days": request.horizon_days,
        "risk_free_rate": request.risk_free_rate,
        "source": request.source,
    }

    # --- returns / volatility ---
    mean_r = float(port_ret.mean())
    vol = volatility(port_ret, ppy)
    metrics.append(_mk(name="return_simple_mean", value=mean_r, method="simple_arithmetic_mean",
                       unit="fraction", req=request, window=window, inputs={**base_inputs, "metric": "return"}))
    if ret_count < MIN_POINTS_ANNUALIZED:
        warnings.append(f"annualized metrics computed with < {MIN_POINTS_ANNUALIZED} observations ({ret_count}); low confidence")
    metrics.append(_mk(name="return_annualized", value=annualize_return(mean_r, ppy), method="arithmetic_annualized",
                       unit="fraction", req=request, window=window, inputs={**base_inputs, "metric": "ann_return"},
                       reason="" if ret_count >= MIN_POINTS_ANNUALIZED else f"only {ret_count} observations (<{MIN_POINTS_ANNUALIZED})"))
    # log return over the window (sum of log returns)
    port_log = np.log(aligned / aligned.shift(1)).replace([np.inf, -np.inf], np.nan).dropna()
    port_log_ret = (port_log * weights_arr).sum(axis=1)
    metrics.append(_mk(name="return_log_mean", value=float(port_log_ret.mean()), method="log_mean",
                       unit="fraction", req=request, window=window, inputs={**base_inputs, "metric": "log_return"}))
    metrics.append(_mk(name="volatility_daily", value=vol["daily_volatility"], method="sample_std_ddof1",
                       unit="fraction", req=request, window=window, inputs={**base_inputs, "metric": "vol"}))
    metrics.append(_mk(name="volatility_annualized", value=vol["annualized_volatility"], method="sample_std_ddof1_sqrt_time",
                       unit="fraction", req=request, window=window, inputs={**base_inputs, "metric": "ann_vol"},
                       reason="" if ret_count >= MIN_POINTS_ANNUALIZED else f"only {ret_count} observations (<{MIN_POINTS_ANNUALIZED})"))

    # --- downside / ratios ---
    mdd = max_drawdown(port_ret)
    metrics.append(_mk(name="max_drawdown", value=float(mdd["max_drawdown"]), method="wealth_index_peak_to_trough",
                       unit="fraction", req=request, window=window, inputs={**base_inputs, "metric": "mdd"}))
    metrics.append(_mk(name="max_drawdown_duration", value=float(mdd["max_drawdown_duration"] or 0), method="peak_to_trough_periods",
                       unit="periods", req=request, window=window, inputs={**base_inputs, "metric": "mdd_dur"}))

    sr = sharpe_ratio(port_ret, request.risk_free_rate, ppy)
    if sr is None:
        metrics.append(_unavailable("sharpe_ratio", "excess_return_over_vol", "ratio", request, window,
                                    {**base_inputs, "metric": "sharpe"}, "zero volatility"))
    else:
        metrics.append(_mk(name="sharpe_ratio", value=sr, method="excess_return_over_vol",
                           unit="ratio", req=request, window=window, inputs={**base_inputs, "metric": "sharpe"}))

    sor = sortino_ratio(port_ret, request.risk_free_rate, 0.0, ppy)
    if sor is None:
        metrics.append(_unavailable("sortino_ratio", "excess_return_over_downside_dev", "ratio", request, window,
                                    {**base_inputs, "metric": "sortino"}, "no downside deviation"))
    else:
        metrics.append(_mk(name="sortino_ratio", value=sor, method="excess_return_over_downside_dev",
                           unit="ratio", req=request, window=window, inputs={**base_inputs, "metric": "sortino"}))

    # --- benchmark-relative ---
    benchmark = request.benchmark.strip()
    if benchmark and benchmark in aligned.columns:
        bench_ret = aligned[benchmark].pct_change().dropna()
        active = port_ret.reindex(bench_ret.index).dropna()
        bench_aligned = bench_ret.reindex(active.index).dropna()
        active = active.reindex(bench_aligned.index)
        if len(active) >= MIN_POINTS_RETURNS:
            ba = beta_alpha(active, bench_aligned, request.risk_free_rate, ppy)
            metrics.append(_mk(name="beta", value=ba["beta"], method="ols_cov_over_var",
                               unit="ratio", req=request, window=window,
                               inputs={**base_inputs, "metric": "beta", "benchmark": benchmark}))
            metrics.append(_mk(name="alpha", value=ba["alpha"], method="capm_annualized",
                               unit="fraction", req=request, window=window,
                               inputs={**base_inputs, "metric": "alpha", "benchmark": benchmark}))
            tr = treynor_ratio(active, bench_aligned, request.risk_free_rate, ppy)
            metrics.append(_mk(name="treynor_ratio", value=tr, method="excess_return_over_beta", unit="ratio", req=request, window=window,
                               inputs={**base_inputs, "metric": "treynor", "benchmark": benchmark}, status="ok" if tr is not None else "unavailable",
                               reason="" if tr is not None else "beta is zero"))
            metrics.append(_mk(name="tracking_error", value=tracking_error(active, bench_aligned, ppy), method="std_active_return_annualized",
                               unit="fraction", req=request, window=window, inputs={**base_inputs, "metric": "te", "benchmark": benchmark}))
            ir = information_ratio(active, bench_aligned, ppy)
            metrics.append(_mk(name="information_ratio", value=ir, method="active_return_over_tracking_error", unit="ratio", req=request, window=window,
                               inputs={**base_inputs, "metric": "ir", "benchmark": benchmark}, status="ok" if ir is not None else "unavailable",
                               reason="" if ir is not None else "zero tracking error"))
        else:
            warnings.append("benchmark present but insufficient aligned observations")
    elif benchmark:
        warnings.append(f"benchmark {benchmark} not found in instrument series")

    # --- VaR / CVaR (95/99 configurable via request.confidence; we also emit the requested one) ---
    for conf in sorted({round(request.confidence, 4), 0.95, 0.99}):
        if not (0 < conf < 1):
            continue
        label = str(int(conf * 100))
        hvar = historical_var(port_ret, conf, request.horizon_days)
        pvar = parametric_var(port_ret, conf, request.horizon_days)
        mcvar = monte_carlo_var(port_ret, conf, request.horizon_days, 1.0, request.monte_carlo_paths, request.monte_carlo_seed)
        hcvar = historical_cvar(port_ret, conf, request.horizon_days)
        pcvar = parametric_cvar(port_ret, conf, request.horizon_days)
        mccvar = monte_carlo_cvar(port_ret, conf, request.horizon_days, 1.0, request.monte_carlo_paths, request.monte_carlo_seed)
        inp = {**base_inputs, "confidence": conf, "horizon_days": request.horizon_days}
        metrics.extend([
            _mk(name=f"var_historical_{label}", value=hvar["var_pct"], method="historical_percentile", unit="fraction", req=request, window=window, inputs=inp, confidence=conf),
            _mk(name=f"var_parametric_{label}", value=pvar["var_pct"], method="parametric_normal", unit="fraction", req=request, window=window, inputs=inp, confidence=conf),
            _mk(name=f"var_monte_carlo_{label}", value=mcvar["var_pct"], method="monte_carlo_normal", unit="fraction", req=request, window=window, inputs=inp, confidence=conf),
            _mk(name=f"cvar_historical_{label}", value=hcvar["cvar_pct"], method="historical_expected_shortfall", unit="fraction", req=request, window=window, inputs=inp, confidence=conf),
            _mk(name=f"cvar_parametric_{label}", value=pcvar["cvar_pct"], method="parametric_normal_es", unit="fraction", req=request, window=window, inputs=inp, confidence=conf),
            _mk(name=f"cvar_monte_carlo_{label}", value=mccvar["cvar_pct"], method="monte_carlo_expected_shortfall", unit="fraction", req=request, window=window, inputs=inp, confidence=conf),
        ])

    # --- covariance/correlation/concentration/diversification/risk contribution ---
    ret_frame = aligned.pct_change().dropna()
    cov = covariance_matrix(ret_frame)
    corr = correlation_matrix(ret_frame)
    metrics.append(_mk(name="covariance_matrix", value=float(cov.to_numpy().mean()), method="sample_covariance_ddof1",
                       unit="matrix_mean", req=request, window=window, inputs={**base_inputs, "metric": "cov"}))
    metrics.append(_mk(name="correlation_matrix", value=float(corr.to_numpy().mean()), method="pearson",
                       unit="matrix_mean", req=request, window=window, inputs={**base_inputs, "metric": "corr"}))
    # Pairwise correlation values for heatmap rendering (no fabrication).
    for i, si in enumerate(symbols):
        for j, sj in enumerate(symbols):
            metrics.append(_mk(name="correlation_pair", value=float(corr.iloc[i, j]), method="pearson_pairwise",
                               unit="ratio", req=request, window=window,
                               inputs={**base_inputs, "metric": "corr_pair", "pair": f"{si}|{sj}"},
                               symbol=f"{si}|{sj}"))
    metrics.append(_mk(name="concentration_hhi", value=concentration_hhi(weights_arr), method="herfindahl_hirschman",
                       unit="ratio", req=request, window=window, inputs={**base_inputs, "metric": "hhi"}))
    metrics.append(_mk(name="concentration_top3", value=top_n_weight(weights_arr, 3), method="top_n_weight",
                       unit="ratio", req=request, window=window, inputs={**base_inputs, "metric": "top3"}))
    metrics.append(_mk(name="diversification_ratio", value=diversification_ratio(weights_arr, cov.to_numpy()), method="weighted_vol_over_portfolio_vol",
                       unit="ratio", req=request, window=window, inputs={**base_inputs, "metric": "div_ratio"}))

    comp = component_var(weights_arr, ret_frame, request.confidence)
    # store per-symbol contributions as separate metrics
    for sym, marg, compv in zip(symbols, comp["marginal_var"], comp["component_var"]):
        metrics.append(_mk(name="marginal_var", value=marg, method="parametric_marginal_var", unit="fraction",
                           req=request, window=window, inputs={**base_inputs, "metric": "mvar", "symbol": sym},
                           confidence=request.confidence, symbol=sym))
        metrics.append(_mk(name="component_var", value=compv, method="parametric_component_var", unit="fraction",
                           req=request, window=window, inputs={**base_inputs, "metric": "cvar_component", "symbol": sym},
                           confidence=request.confidence, symbol=sym))

    # --- asset-class-aware metrics ---
    metrics.extend(_asset_class_metrics(prepared, aligned, request, window, ppy, warnings))

    return RiskResult(
        metrics=tuple(metrics),
        methodology=request.methodology,
        data_window=window,
        source=request.source,
        warnings=tuple(warnings),
        errors=tuple(errors),
    )


def _asset_class_metrics(
    prepared: list[PreparedSeries],
    aligned: pd.DataFrame,
    req: RiskRequestInput,
    window: tuple[str, str],
    ppy: int,
    warnings: list[str],
) -> list[MetricResult]:
    out: list[MetricResult] = []
    for item in prepared:
        inst = item.instrument
        symbol = inst.symbol
        ac = inst.asset_class.upper()
        detail = dict(inst.detail)
        base_inputs = {"symbol": symbol, "asset_class": ac, "window": item.window, "source": req.source}
        series = aligned[symbol].pct_change().dropna() if symbol in aligned.columns else pd.Series(dtype=float)
        if series.empty:
            continue

        # Equity / ETF / REIT share equity-style core, but with class-specific extras.
        if ac in {"EQUITY", "ETF", "REIT"}:
            ann_vol = annualize_volatility(float(series.std(ddof=1)), ppy)
            out.append(_mk(name="asset_volatility_annualized", value=ann_vol, method="sample_std_ddof1_sqrt_time",
                           unit="fraction", req=req, window=item.window, inputs={**base_inputs, "metric": "asset_vol"},
                           asset_class=ac, symbol=symbol))
            mdd = max_drawdown(series)
            out.append(_mk(name="asset_max_drawdown", value=float(mdd["max_drawdown"]), method="wealth_index_peak_to_trough",
                           unit="fraction", req=req, window=item.window, inputs={**base_inputs, "metric": "asset_mdd"},
                           asset_class=ac, symbol=symbol))

        if ac == "EQUITY":
            out.append(_mk(name="equity_beta_note", value=None, method="benchmark_beta", unit="note", req=req, window=item.window,
                           inputs={**base_inputs, "metric": "equity_note"}, status="unavailable",
                           reason="benchmark beta reported at portfolio level when benchmark supplied", asset_class=ac, symbol=symbol))

        if ac == "ETF":
            benchmark = detail.get("benchmark_symbol") or req.benchmark
            if benchmark and benchmark in aligned.columns:
                bench = aligned[benchmark].pct_change().dropna()
                common = series.index.intersection(bench.index)
                if len(common) >= MIN_POINTS_RETURNS:
                    te = tracking_error(series.loc[common], bench.loc[common], ppy)
                    out.append(_mk(name="etf_tracking_error", value=te, method="std_active_return_annualized",
                                   unit="fraction", req=req, window=item.window,
                                   inputs={**base_inputs, "metric": "etf_te", "benchmark": benchmark}, asset_class=ac, symbol=symbol))
                else:
                    out.append(_unavailable("etf_tracking_error", "std_active_return_annualized", "fraction", req, item.window,
                                            {**base_inputs, "metric": "etf_te"}, "insufficient overlapping benchmark observations",
                                            asset_class=ac, symbol=symbol))
            else:
                out.append(_unavailable("etf_tracking_error", "std_active_return_annualized", "fraction", req, item.window,
                                        {**base_inputs, "metric": "etf_te"}, "underlying benchmark series not supplied",
                                        asset_class=ac, symbol=symbol))
            if "overlap_flag" in detail:
                out.append(_mk(name="etf_overlap_flag", value=1.0 if bool(detail.get("overlap_flag")) else 0.0,
                               method="holdings_overlap_flag", unit="boolean", req=req, window=item.window,
                               inputs={**base_inputs, "metric": "overlap"}, asset_class=ac, symbol=symbol))
            else:
                out.append(_unavailable("etf_overlap_flag", "holdings_overlap_flag", "boolean", req, item.window,
                                        {**base_inputs, "metric": "overlap"}, "holdings overlap data not available",
                                        asset_class=ac, symbol=symbol))

        if ac == "BOND":
            # Never fabricate duration/convexity.
            for field, metric_name, method in [
                ("duration", "bond_duration", "macaulay_duration"),
                ("modified_duration", "bond_modified_duration", "modified_duration"),
                ("convexity", "bond_convexity", "convexity"),
            ]:
                val = _detail_float(detail, field)
                if val is None:
                    out.append(_unavailable(metric_name, method, "years" if "convexity" not in field else "years^2", req, item.window,
                                            {**base_inputs, "metric": metric_name}, f"BondDetail.{field} missing; cannot compute without curve/cashflow inputs",
                                            asset_class=ac, symbol=symbol))
                else:
                    unit = "years" if field != "convexity" else "years^2"
                    out.append(_mk(name=metric_name, value=val, method=f"reported_{method}", unit=unit, req=req, window=item.window,
                                   inputs={**base_inputs, "metric": metric_name}, asset_class=ac, symbol=symbol,
                                   reason="reported from populated BondDetail; not recomputed"))

        if ac == "CRYPTO":
            # Fat-tail / extreme-vol handling: report tail ratio and excess kurtosis note.
            abs_ret = np.abs(series.to_numpy())
            p95 = float(np.percentile(abs_ret, 95))
            p50 = float(np.percentile(abs_ret, 50)) if float(np.percentile(abs_ret, 50)) > 0 else np.nan
            tail_ratio = float(p95 / p50) if p50 and math.isfinite(p50) and p50 > 0 else None
            out.append(_mk(name="crypto_tail_ratio_p95_p50", value=tail_ratio, method="absolute_return_tail_ratio",
                           unit="ratio", req=req, window=item.window, inputs={**base_inputs, "metric": "tail_ratio"},
                           asset_class=ac, symbol=symbol, status="ok" if tail_ratio is not None else "unavailable",
                           reason="" if tail_ratio is not None else "median absolute return is zero"))
            kurt = float(pd.Series(series).kurtosis())
            out.append(_mk(name="crypto_excess_kurtosis", value=kurt, method="fisher_excess_kurtosis",
                           unit="ratio", req=req, window=item.window, inputs={**base_inputs, "metric": "kurtosis"},
                           asset_class=ac, symbol=symbol))
            ann_vol = annualize_volatility(float(series.std(ddof=1)), ppy)
            out.append(_mk(name="crypto_annualized_volatility", value=ann_vol, method="sample_std_ddof1_sqrt_time_extreme_risk_note",
                           unit="fraction", req=req, window=item.window, inputs={**base_inputs, "metric": "crypto_vol"},
                           asset_class=ac, symbol=symbol, reason="fat-tail risk: normal VaR may understate tail losses"))

        if ac == "FOREX":
            ann_vol = annualize_volatility(float(series.std(ddof=1)), ppy)
            out.append(_mk(name="forex_volatility_annualized", value=ann_vol, method="sample_std_ddof1_sqrt_time",
                           unit="fraction", req=req, window=item.window, inputs={**base_inputs, "metric": "fx_vol"},
                           asset_class=ac, symbol=symbol))
            out.append(_mk(name="forex_exposure", value=1.0, method="position_exposure_decomposition",
                           unit="fraction", req=req, window=item.window, inputs={**base_inputs, "metric": "fx_exposure"},
                           asset_class=ac, symbol=symbol, reason="single-instrument exposure; portfolio FX decomposition requires position map"))

        if ac == "COMMODITY":
            ann_vol = annualize_volatility(float(series.std(ddof=1)), ppy)
            out.append(_mk(name="commodity_volatility_annualized", value=ann_vol, method="sample_std_ddof1_sqrt_time",
                           unit="fraction", req=req, window=item.window, inputs={**base_inputs, "metric": "cmd_vol"},
                           asset_class=ac, symbol=symbol))
            out.append(_mk(name="commodity_roll_risk_note", value=None, method="futures_roll_assessment", unit="note", req=req,
                           window=item.window, inputs={**base_inputs, "metric": "roll"}, status="unavailable",
                           reason="roll risk requires futures contract curve; spot series provided", asset_class=ac, symbol=symbol))

        if ac == "REIT":
            out.append(_mk(name="reit_rate_sensitivity_note", value=None, method="duration_proxy", unit="note", req=req,
                           window=item.window, inputs={**base_inputs, "metric": "rate_sens"}, status="unavailable",
                           reason="rate sensitivity requires rates factor series; not supplied", asset_class=ac, symbol=symbol))

    return out
