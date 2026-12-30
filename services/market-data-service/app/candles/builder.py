"""Hardened OHLCV candle builder.

Keyed by (symbol, interval). Directional bucket check (roll forward only when a
tick belongs to a later bucket; drop late/out-of-order ticks for the current or
older bucket). Volume accumulated from tick volume. Trade-id dedupe. Lock-guarded.

Emits:
- candle_update (open bar, every accepted tick)
- candle_close  (finalized bar, on bucket rollover only; never on stop)

Gap honesty: gaps are detected and reported; this builder never fabricates a
carried-forward close for missing buckets.
"""
from __future__ import annotations

import threading
from dataclasses import dataclass
from typing import Callable

from ..streaming.models import Tick
from .models import CandleBar, CandleEvent, INTERVAL_MS, bucket_start_ms


@dataclass
class _OpenCandle:
    symbol: str
    interval: str
    bucket_start_ms: int
    open: float
    high: float
    low: float
    close: float
    volume: float
    trade_count: int
    source: str
    delayed_flag: bool
    seen_trade_ids: set[str]
    venue_symbol: str | None = None
    quote_asset: str | None = None
    last_update_ms: int | None = None

    def to_bar(self, *, is_closed: bool) -> CandleBar:
        return CandleBar(
            symbol=self.symbol,
            interval=self.interval,
            bucket_start_ms=self.bucket_start_ms,
            open=self.open,
            high=self.high,
            low=self.low,
            close=self.close,
            volume=self.volume,
            trade_count=self.trade_count,
            source=self.source,
            delayed_flag=self.delayed_flag,
            is_closed=is_closed,
            venue_symbol=self.venue_symbol,
            quote_asset=self.quote_asset,
            last_update_ms=self.last_update_ms,
        )


@dataclass(frozen=True)
class GapDetected:
    symbol: str
    interval: str
    expected_bucket_start_ms: int
    actual_bucket_start_ms: int
    last_closed_bucket_start_ms: int | None


class CandleBuilder:
    def __init__(self) -> None:
        self._lock = threading.Lock()
        self._open: dict[tuple[str, str], _OpenCandle] = {}
        self._last_closed_bucket: dict[tuple[str, str], int] = {}

    @staticmethod
    def _trade_id(tick: Tick) -> str:
        # Prefer provider trade id when present (Binance). Fall back to a stable
        # composite key to prevent double-counting duplicated messages without inventing data.
        if tick.trade_id:
            return f"{tick.source}|{tick.symbol}|trade|{tick.trade_id}"
        vol = "" if tick.volume is None else repr(tick.volume)
        return f"{tick.source}|{tick.symbol}|{tick.ts_utc_ms}|{repr(tick.price)}|{vol}"

    def ingest_tick(
        self,
        tick: Tick,
        interval: str,
        *,
        on_event: Callable[[CandleEvent], None] | None = None,
        on_gap: Callable[[GapDetected], None] | None = None,
    ) -> list[CandleEvent]:
        if interval not in INTERVAL_MS:
            raise ValueError(f"unsupported_interval:{interval}")
        events: list[CandleEvent] = []
        trade_id = self._trade_id(tick)
        bucket = bucket_start_ms(tick.ts_utc_ms, interval)
        key = (tick.symbol, interval)

        with self._lock:
            current = self._open.get(key)
            if current is None:
                gap = self._gap_for(key, bucket, interval, tick.symbol)
                if gap is not None:
                    if on_gap is not None:
                        on_gap(gap)
                    # Do not open a bar that would skip missing buckets; caller reconciles.
                    return []
                self._open[key] = self._new_open(tick, interval, bucket, trade_id)
                current = self._open[key]
                events.append(CandleEvent("candle_update", current.to_bar(is_closed=False)))
                self._emit(events, on_event)
                return events

            if bucket < current.bucket_start_ms:
                # Late/out-of-order tick for an older bucket: drop. Never mutate closed history.
                return []

            if bucket == current.bucket_start_ms:
                if trade_id in current.seen_trade_ids:
                    return []
                current.seen_trade_ids.add(trade_id)
                current.high = max(current.high, tick.price)
                current.low = min(current.low, tick.price)
                current.close = tick.price
                current.volume += float(tick.volume or 0.0)
                current.trade_count += 1
                # keep the most recent provenance flags; source stays the bar's source
                current.delayed_flag = bool(tick.delayed_flag)
                if tick.ts_utc_ms is not None:
                    current.last_update_ms = tick.ts_utc_ms
                events.append(CandleEvent("candle_update", current.to_bar(is_closed=False)))
                self._emit(events, on_event)
                return events

            # bucket > current.bucket_start_ms: roll forward (directional only).
            closed = current.to_bar(is_closed=True)
            self._last_closed_bucket[key] = current.bucket_start_ms
            events.append(CandleEvent("candle_close", closed))

            gap = self._gap_for(key, bucket, interval, tick.symbol, last_closed=current.bucket_start_ms)
            if gap is not None:
                # Close the previous real bar, but do NOT open the new bucket across a gap.
                del self._open[key]
                if on_gap is not None:
                    on_gap(gap)
                self._emit(events, on_event)
                return events

            self._open[key] = self._new_open(tick, interval, bucket, trade_id)
            events.append(CandleEvent("candle_update", self._open[key].to_bar(is_closed=False)))
            self._emit(events, on_event)
            return events

    def _gap_for(
        self,
        key: tuple[str, str],
        new_bucket: int,
        interval: str,
        symbol: str,
        *,
        last_closed: int | None = None,
    ) -> GapDetected | None:
        last = last_closed if last_closed is not None else self._last_closed_bucket.get(key)
        if last is None:
            return None
        step = INTERVAL_MS[interval]
        expected = last + step
        if new_bucket > expected:
            return GapDetected(
                symbol=symbol,
                interval=interval,
                expected_bucket_start_ms=expected,
                actual_bucket_start_ms=new_bucket,
                last_closed_bucket_start_ms=last,
            )
        return None

    @staticmethod
    def _new_open(tick: Tick, interval: str, bucket: int, trade_id: str) -> _OpenCandle:
        return _OpenCandle(
            symbol=tick.symbol,
            interval=interval,
            bucket_start_ms=bucket,
            open=tick.price,
            high=tick.price,
            low=tick.price,
            close=tick.price,
            volume=float(tick.volume or 0.0),
            trade_count=1,
            source=tick.source,
            delayed_flag=bool(tick.delayed_flag),
            seen_trade_ids={trade_id},
            venue_symbol=getattr(tick, "venue_symbol", None),
            quote_asset=getattr(tick, "quote_asset", None),
            last_update_ms=tick.ts_utc_ms,
        )

    @staticmethod
    def _emit(events: list[CandleEvent], on_event: Callable[[CandleEvent], None] | None) -> None:
        if on_event is None:
            return
        for event in events:
            on_event(event)

    def snapshot_open(self, symbol: str, interval: str) -> CandleBar | None:
        with self._lock:
            current = self._open.get((symbol, interval))
            return None if current is None else current.to_bar(is_closed=False)

    def mark_closed_bucket(self, symbol: str, interval: str, bucket_start: int) -> None:
        """Record a reconciled/known-closed bucket so gap detection stays honest."""
        with self._lock:
            key = (symbol, interval)
            prev = self._last_closed_bucket.get(key)
            if prev is None or bucket_start > prev:
                self._last_closed_bucket[key] = bucket_start
            current = self._open.get(key)
            if current is not None and current.bucket_start_ms <= bucket_start:
                # Reconciled data supersedes a stale open bar.
                del self._open[key]
