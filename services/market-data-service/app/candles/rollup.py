"""Roll up closed 1m candles into higher timeframes.

Higher timeframes inherit 1m gap rules: we only emit a rollup candle_close when
all constituent 1m buckets for that higher-timeframe window are present and were
closed. Missing 1m bars => no rollup candle emitted (gap stays visible).
"""
from __future__ import annotations

from dataclasses import dataclass

from .models import CandleBar, CandleEvent, INTERVAL_MS, ROLLUP_SOURCES, bucket_start_ms


@dataclass
class _RollupState:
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
    expected_1m: set[int]
    seen_1m: set[int]
    venue_symbol: str | None = None
    quote_asset: str | None = None

    def to_bar(self) -> CandleBar:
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
            is_closed=True,
            venue_symbol=self.venue_symbol,
            quote_asset=self.quote_asset,
        )


class CandleRollup:
    def __init__(self) -> None:
        self._state: dict[tuple[str, str, int], _RollupState] = {}

    def ingest_closed_1m(self, bar: CandleBar) -> list[CandleEvent]:
        if bar.interval != "1m" or not bar.is_closed:
            return []
        events: list[CandleEvent] = []
        for interval, source in ROLLUP_SOURCES.items():
            if source != "1m":
                continue
            bucket = bucket_start_ms(bar.bucket_start_ms, interval)
            key = (bar.symbol, interval, bucket)
            state = self._state.get(key)
            if state is None:
                step = INTERVAL_MS["1m"]
                expected = set(range(bucket, bucket + INTERVAL_MS[interval], step))
                state = _RollupState(
                    symbol=bar.symbol,
                    interval=interval,
                    bucket_start_ms=bucket,
                    open=bar.open,
                    high=bar.high,
                    low=bar.low,
                    close=bar.close,
                    volume=bar.volume,
                    trade_count=bar.trade_count,
                    source=bar.source,
                    delayed_flag=bar.delayed_flag,
                    expected_1m=expected,
                    seen_1m=set(),
                    venue_symbol=bar.venue_symbol,
                    quote_asset=bar.quote_asset,
                )
                self._state[key] = state
            else:
                state.high = max(state.high, bar.high)
                state.low = min(state.low, bar.low)
                state.close = bar.close
                state.volume += bar.volume
                state.trade_count += bar.trade_count
                state.delayed_flag = bool(state.delayed_flag or bar.delayed_flag)
                # source stays the original bar source (same provider expected)

            state.seen_1m.add(bar.bucket_start_ms)
            if state.expected_1m.issubset(state.seen_1m):
                events.append(CandleEvent("candle_close", state.to_bar()))
                del self._state[key]
        return events

    def drop_incomplete(self, symbol: str, interval: str, bucket_start: int) -> bool:
        """Drop an incomplete rollup window (gap). Returns True if something was dropped."""
        return self._state.pop((symbol, interval, bucket_start), None) is not None
