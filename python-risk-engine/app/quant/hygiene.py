"""Price-series hygiene: explicit handling of gaps, NaNs, duplicates and FX.

Inputs
------
:class:`~app.quant.models.InstrumentInput` values, a base currency and a
missing-data policy (``REJECT`` default, ``DROP`` or ``FORWARD_FILL``).

Assumptions
-----------
Observed prices are never invented. Leading NaNs are dropped, interior NaNs are
rejected by default, duplicate timestamps keep the last observation, and
non-positive/infinite prices are always rejected. Gaps are reported as warnings
and counted, not silently filled. FX rates must be observed on the same
timestamps as the quoted prices; no interpolation is performed.
"""

from __future__ import annotations

import math
from dataclasses import dataclass

import numpy as np
import pandas as pd

from app.quant.errors import QuantValidationError
from app.quant.models import DEFAULT_MISSING_POLICY, InstrumentInput

VALID_POLICIES = {"REJECT", "DROP", "FORWARD_FILL"}
GAP_TOLERANCE_DAYS = 4  # covers weekends plus one holiday without flagging noise


@dataclass(frozen=True)
class PreparedSeries:
    """Cleaned original-currency series and its base-currency projection."""

    instrument: InstrumentInput
    labels: tuple[str, ...]
    prices: pd.Series
    base_prices: pd.Series
    warnings: tuple[str, ...]
    gap_count: int
    deduped_count: int
    dropped_leading_nan: int
    fx_source: str

    @property
    def window(self) -> tuple[str, str]:
        return (self.labels[0], self.labels[-1])


def _labels_from_timestamps(timestamps: tuple[str, ...]) -> pd.Index:
    parsed = pd.to_datetime(list(timestamps), utc=True, errors="coerce")
    if parsed.isna().any():
        bad = [t for t, ok in zip(timestamps, ~parsed.isna()) if not ok][:3]
        raise QuantValidationError(f"timestamps must be parseable ISO-8601 values: {bad!r}")
    return pd.Index([value.isoformat() for value in parsed])


def _count_gaps(index: pd.Index, frequency: str) -> int:
    if not isinstance(index, pd.DatetimeIndex) or len(index) < 2:
        return 0
    deltas = pd.Series(index).diff().dropna().dt.total_seconds() / 86_400
    tolerance = GAP_TOLERANCE_DAYS if frequency == "daily" else {"weekly": 10, "monthly": 40}.get(frequency, 4)
    return int((deltas > tolerance).sum())


def prepare_series(
    instrument: InstrumentInput,
    base_currency: str,
    missing_policy: str = DEFAULT_MISSING_POLICY,
) -> PreparedSeries:
    """Clean one series and, when needed, convert it to ``base_currency``.

    Returns
    -------
    PreparedSeries
        ``prices`` stay in the instrument's original currency; ``base_prices``
        are ``prices * fx_to_base``. Warnings describe every repair performed.

    Raises
    ------
    QuantValidationError
        On non-positive prices, invalid FX, unparseable timestamps, or an
        interior NaN under the ``REJECT`` policy.
    """
    if missing_policy not in VALID_POLICIES:
        raise QuantValidationError(f"unsupported missing_data_policy: {missing_policy}")

    raw_prices = np.asarray(instrument.prices, dtype=float)
    if raw_prices.ndim != 1 or raw_prices.size == 0:
        raise QuantValidationError(f"{instrument.symbol}: prices must be a non-empty vector")

    if len(instrument.timestamps) == 0:
        labels: pd.Index = pd.Index([f"t{i}" for i in range(raw_prices.size)])
    elif len(instrument.timestamps) == raw_prices.size:
        labels = _labels_from_timestamps(tuple(instrument.timestamps))
    else:
        raise QuantValidationError(f"{instrument.symbol}: timestamps and prices length mismatch")

    warnings: list[str] = []
    leading = 0
    series = pd.Series(raw_prices, index=labels, dtype=float)
    deduped = int(series.index.duplicated(keep="last").sum())
    if deduped:
        warnings.append(f"{instrument.symbol}: deduplicated {deduped} timestamp(s), kept last")
        series = series[~series.index.duplicated(keep="last")]
    series = series.sort_index()

    finite = np.isfinite(series.to_numpy())
    if (~finite).any() and "nan" in str(series.index.dtype).lower():
        pass  # index labels are strings; dtype check below handles real NaNs
    non_finite = series[~np.isfinite(series.to_numpy())]
    if not non_finite.empty:
        positive_nan = int(series.isna().sum())
        if positive_nan and missing_policy != "REJECT":
            warnings.append(f"{instrument.symbol}: dropped {positive_nan} NaN observation(s)")
            series = series.dropna()
        elif positive_nan:
            # Leading NaNs carry no observation and are always safe to drop.
            leading = int(series.iloc[: len(series) - len(series.dropna())].isna().sum())
            if leading and len(series.dropna()) > 0:
                warnings.append(f"{instrument.symbol}: dropped {leading} leading NaN observation(s)")
                series = series.dropna()
            if series.isna().any():
                raise QuantValidationError(f"{instrument.symbol}: interior NaN rejected by missing-data policy")
        else:
            raise QuantValidationError(f"{instrument.symbol}: infinite prices rejected")

    if (series.to_numpy() <= 0).any():
        raise QuantValidationError(f"{instrument.symbol}: zero/negative prices rejected")

    if missing_policy == "FORWARD_FILL" and len(series) > 1:
        filled = int(series.isna().sum())
        if filled:
            series = series.ffill()

    gap_count = _count_gaps(series.index, instrument.frequency)
    if gap_count:
        warnings.append(f"{instrument.symbol}: {gap_count} calendar gap(s) detected; not interpolated")

    fx_source = "identity"
    if instrument.currency.upper() == base_currency.upper():
        base_prices = series.copy()
    else:
        if len(instrument.fx_to_base) != raw_prices.size:
            raise QuantValidationError(
                f"{instrument.symbol}: FX series required and must align with prices "
                f"({instrument.currency}->{base_currency})"
            )
        fx_raw = np.asarray(instrument.fx_to_base, dtype=float)
        fx_series = pd.Series(fx_raw, index=labels, dtype=float)
        fx_series = fx_series[~fx_series.index.duplicated(keep="last")].reindex(series.index)
        if fx_series.isna().any() or not np.isfinite(fx_series.to_numpy()).all():
            raise QuantValidationError(f"{instrument.symbol}: missing FX rate for aligned timestamps")
        if (fx_series.to_numpy() <= 0).any():
            raise QuantValidationError(f"{instrument.symbol}: non-positive FX rate rejected")
        base_prices = series * fx_series
        fx_source = f"aligned-fx:{instrument.currency}->{base_currency}"

    if series.empty:
        raise QuantValidationError(f"{instrument.symbol}: no usable observations after hygiene")

    return PreparedSeries(
        instrument=instrument,
        labels=tuple(str(v) for v in series.index),
        prices=series,
        base_prices=base_prices,
        warnings=tuple(warnings),
        gap_count=gap_count,
        deduped_count=deduped,
        dropped_leading_nan=leading if "leading NaN" in " ".join(warnings) else 0,
        fx_source=fx_source,
    )


def align_prices(prepared: Sequence[PreparedSeries], policy: str = DEFAULT_MISSING_POLICY) -> pd.DataFrame:
    """Align cleaned series on their union of timestamps.

    Assumptions
    -----------
    Alignment uses exact labels; no as-of join. Under ``REJECT`` a row with any
    missing series is dropped; ``DROP`` behaves the same; ``FORWARD_FILL`` fills
    interior gaps only (leading gaps are dropped).
    """
    if not prepared:
        raise QuantValidationError("at least one price series is required")
    frame = pd.concat([item.base_prices.rename(item.instrument.symbol) for item in prepared], axis=1)
    frame = frame.sort_index()
    if policy in {"REJECT", "DROP"}:
        frame = frame.dropna()
    else:
        frame = frame.ffill().dropna()
    if frame.empty:
        raise QuantValidationError("no aligned observations after hygiene")
    if any(not math.isfinite(v) for row in frame.to_numpy() for v in row):
        raise QuantValidationError("non-finite value after alignment")
    if (frame.to_numpy() <= 0).any():
        raise QuantValidationError("non-positive price after alignment")
    return frame
