"""Input/output contracts for the authoritative risk engine.

Every value returned to a caller is a :class:`MetricResult`, which carries the
method, hashed inputs, window and all conventions needed to cite the number.
"""

from __future__ import annotations

from collections.abc import Mapping, Sequence
from dataclasses import dataclass, field
from typing import Any

DEFAULT_FREQUENCY = "daily"
DEFAULT_ADJUSTMENT = "NONE"
DEFAULT_MISSING_POLICY = "REJECT"
DEFAULT_DATA_SOURCE = "synthetic-fixture"
ANNUALIZATION = {"daily": 252, "weekly": 52, "monthly": 12}


@dataclass(frozen=True)
class InstrumentInput:
    """One price series.

    Inputs
    ------
    symbol : str
        Provider-independent symbol (e.g. ``AAPL``).
    currency : str
        ISO-4217 currency of the *quoted* prices; never overwritten by FX.
    timestamps : Sequence[str]
        ISO-8601 ``asOf`` timestamps, oldest to newest.
    prices : Sequence[float]
        Positive, finite observed prices aligned with ``timestamps``.
    asset_class : str
        EQUITY | ETF | FUND | BOND | COMMODITY | FOREX | CRYPTO | REIT.
    frequency : str
        daily (default), weekly or monthly.
    adjustment_type : str
        NONE (default), SPLIT, DIVIDEND or TOTAL_RETURN.
    fx_to_base : Sequence[float]
        Optional units of base currency per quoted-currency unit, aligned to
        ``timestamps``. Required when ``currency != base_currency``.
    detail : Mapping[str, Any]
        Asset-class detail fields (e.g. BondDetail duration/convexity). Missing
        fields produce an ``unavailable`` metric with a reason, never a guess.

    Assumptions
    -----------
    Prices are already in the stated currency and adjustment type; FX rates are
    observed on the same timestamps and are not interpolated.
    """

    symbol: str
    currency: str
    timestamps: Sequence[str] = field(default_factory=tuple)
    prices: Sequence[float] = field(default_factory=tuple)
    asset_class: str = "EQUITY"
    frequency: str = DEFAULT_FREQUENCY
    adjustment_type: str = DEFAULT_ADJUSTMENT
    fx_to_base: Sequence[float] = field(default_factory=tuple)
    detail: Mapping[str, Any] = field(default_factory=dict)


@dataclass(frozen=True)
class RiskRequestInput:
    """Request-level inputs and assumptions.

    ``window`` is an informational label (e.g. ``1Y``); the actual data window
    is always reported from the supplied timestamps. ``benchmark`` is a symbol
    that must also appear in ``instruments``. ``base_currency`` drives FX
    alignment; ``confidence`` and ``horizon_days`` drive VaR/CVaR.
    """

    portfolio_id: str
    instruments: Sequence[InstrumentInput]
    base_currency: str = "USD"
    window: str = "MAX"
    frequency: str = DEFAULT_FREQUENCY
    confidence: float = 0.95
    horizon_days: int = 1
    benchmark: str = ""
    risk_free_rate: float = 0.0
    missing_data_policy: str = DEFAULT_MISSING_POLICY
    monte_carlo_seed: int | None = 42
    monte_carlo_paths: int = 10_000
    source: str = DEFAULT_DATA_SOURCE
    methodology: str = "m4-quant-v1"


@dataclass(frozen=True)
class CalculationIssue:
    """Structured, caller-safe error or warning."""

    code: str
    message: str
    metric: str = ""
    field: str = ""


@dataclass(frozen=True)
class MetricResult:
    """A single traceable metric.

    ``value`` is ``None`` when ``status == 'unavailable'``; ``reason`` then
    states exactly which input was missing. No unavailable metric is zeroed.
    """

    name: str
    value: float | None
    method: str
    unit: str
    inputs_hash: str
    data_window: tuple[str, str]
    frequency: str
    currency: str
    annualization: str
    data_source: str
    confidence: float | None = None
    status: str = "ok"
    reason: str = ""
    asset_class: str = ""
    symbol: str = ""

    def as_dict(self) -> dict[str, Any]:
        return {
            "name": self.name,
            "value": self.value,
            "method": self.method,
            "unit": self.unit,
            "inputs_hash": self.inputs_hash,
            "data_window_start": self.data_window[0],
            "data_window_end": self.data_window[1],
            "frequency": self.frequency,
            "confidence": self.confidence,
            "currency": self.currency,
            "annualization": self.annualization,
            "data_source": self.data_source,
            "status": self.status,
            "reason": self.reason,
            "asset_class": self.asset_class,
            "symbol": self.symbol,
        }


@dataclass(frozen=True)
class RiskResult:
    """Full metric set plus provenance that travels back over gRPC."""

    metrics: tuple[MetricResult, ...]
    methodology: str
    data_window: tuple[str, str]
    source: str
    warnings: tuple[str, ...] = field(default_factory=tuple)
    errors: tuple[CalculationIssue, ...] = field(default_factory=tuple)
