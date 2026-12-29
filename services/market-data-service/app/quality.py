"""Candle-quality gate.

Mirrors src/PortfolioRisk.Infrastructure/MarketData/Candles/CandleProviders.cs
(CandleSeriesQuality.Evaluate) so historical OHLCV obeys the same honesty rules
as the existing EOD path: insufficient, duplicate-heavy, non-positive, flat or
near-zero-variance series are never returned as Ok.
"""

from __future__ import annotations

from dataclasses import dataclass

from .models import Candle


@dataclass(frozen=True)
class QualityResult:
    is_degraded: bool
    reason: str | None = None

    def to_dict(self) -> dict[str, object]:
        return {"isDegraded": self.is_degraded, "reason": self.reason}


def evaluate_quality(
    candles: list[Candle],
    min_bars: int = 20,
    max_duplicate_date_ratio: float = 0.05,
    min_return_std: float = 1e-5,
    max_zero_return_ratio: float = 0.80,
) -> QualityResult:
    if len(candles) < min_bars:
        return QualityResult(True, f"insufficient_bars:{len(candles)}<{min_bars}")

    timestamps = [c.t for c in candles]
    duplicate_ratio = 1.0 - (len(set(timestamps)) / len(timestamps))
    if duplicate_ratio > max_duplicate_date_ratio:
        return QualityResult(True, f"duplicate_dates_ratio:{duplicate_ratio:.3f}")

    closes = [c.c for c in candles]
    if any(c <= 0 for c in closes):
        return QualityResult(True, "non_positive_close")

    returns = []
    for i in range(1, len(closes)):
        prev = closes[i - 1]
        if prev == 0:
            return QualityResult(True, "zero_prev_close")
        returns.append((closes[i] - prev) / prev)
    if not returns:
        return QualityResult(True, "insufficient_returns")

    zero_ratio = sum(1 for r in returns if abs(r) < 1e-12) / len(returns)
    if zero_ratio > max_zero_return_ratio:
        return QualityResult(True, f"stale_flat_series:zero_return_ratio={zero_ratio:.3f}")

    mean = sum(returns) / len(returns)
    variance = sum((r - mean) ** 2 for r in returns) / max(1, len(returns) - 1)
    std = variance**0.5
    if std < min_return_std:
        return QualityResult(True, f"near_zero_variance:return_std={std:.3E}")

    return QualityResult(False, None)
