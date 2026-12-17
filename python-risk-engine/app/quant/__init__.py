"""Authoritative quantitative risk engine (M4).

No numeric risk math exists in .NET or AI layers. All formulas, validation and
traceability metadata originate here. Phase-2 legacy analytics remain untouched.
"""

from __future__ import annotations

from app.quant.engine import calculate_advanced_risk
from app.quant.models import (
    CalculationIssue,
    InstrumentInput,
    MetricResult,
    RiskRequestInput,
    RiskResult,
)
from app.quant.errors import InsufficientDataError, QuantValidationError

__all__ = [
    "CalculationIssue",
    "InsufficientDataError",
    "InstrumentInput",
    "MetricResult",
    "QuantValidationError",
    "RiskRequestInput",
    "RiskResult",
    "calculate_advanced_risk",
]
