"""Candle aggregation + gap detection + reconciliation service.

Subscribes to the Phase 2 tick publisher via an in-process hook (no frontend).
On gap or reconnect, fetches missing historical bars from the Phase 1 /history
router, records them as closed buckets, and only then resumes live aggregation.
Never emits a candle that spans a data gap and never carries a close forward.
"""
from __future__ import annotations

import asyncio
import logging
import os
import threading
from datetime import datetime, timezone
from typing import Any, Callable

from ..registry import ProviderRegistry
from ..streaming.models import Tick
from .builder import CandleBuilder, GapDetected
from .models import CANONICAL_INTERVALS, CandleBar, CandleEvent, INTERVAL_MS, ROLLUP_SOURCES, bucket_start_ms, iso_from_ms
from .publisher import CandlePublisher, NullCandlePublisher, RedisCandlePublisher
from .rollup import CandleRollup

logger = logging.getLogger(__name__)


class CandleAggregationService:
    def __init__(self, provider_registry: ProviderRegistry) -> None:
        self.provider_registry = provider_registry
        self.builder = CandleBuilder()
        self.rollup = CandleRollup()
        self.publisher: CandlePublisher = self._build_publisher()
        self._lock = threading.RLock()
        self._degraded: dict[tuple[str, str, int], str] = {}  # (symbol,interval,bucket) -> reason
        self._reconciling: set[tuple[str, str]] = set()
        self._pending_ticks: dict[tuple[str, str], list[Tick]] = {}
        self._loop: asyncio.AbstractEventLoop | None = None
        self._active_symbols_provider: Callable[[], list[str]] | None = None

    def set_active_symbols_provider(self, provider: Callable[[], list[str]]) -> None:
        self._active_symbols_provider = provider

    @staticmethod
    def _build_publisher() -> CandlePublisher:
        url = (os.environ.get("REDIS_URL") or "").strip()
        if not url:
            return NullCandlePublisher()
        try:
            return RedisCandlePublisher.from_url(url)
        except Exception:
            logger.exception("candle_redis_init_failed")
            return NullCandlePublisher()

    def set_loop(self, loop: asyncio.AbstractEventLoop) -> None:
        self._loop = loop

    async def handle_tick(self, tick: Tick) -> None:
        """Ingest a normalized tick into all supported intervals."""
        for interval in CANONICAL_INTERVALS:
            await self._ingest_interval(tick, interval)

    async def _ingest_interval(self, tick: Tick, interval: str) -> None:
        key = (tick.symbol, interval)
        with self._lock:
            if key in self._reconciling:
                self._pending_ticks.setdefault(key, []).append(tick)
                return

        gaps: list[GapDetected] = []
        events = self.builder.ingest_tick(
            tick,
            interval,
            on_gap=lambda g: gaps.append(g),
        )
        if gaps:
            # Publish the legitimate close (if any) before reconciliation; never a gap fill.
            await self._publish_events(events)
            for gap in gaps:
                await self._handle_gap(gap)
                degraded_reason = self._degraded_reason_for_gap(gap)
                if degraded_reason:
                    logger.warning(
                        "candle_gap_degraded symbol=%s interval=%s reason=%s fabricated=false",
                        gap.symbol,
                        gap.interval,
                        degraded_reason,
                    )
                    return
                # Retry the triggering tick after reconciliation.
                retry_events = self.builder.ingest_tick(tick, interval)
                await self._publish_events(retry_events)
            return

        await self._publish_events(events)

    async def _handle_gap(self, gap: GapDetected) -> None:
        key = (gap.symbol, gap.interval)
        with self._lock:
            if key in self._reconciling:
                return
            self._reconciling.add(key)
            self._pending_ticks.setdefault(key, [])
        try:
            await self._reconcile_gap(gap)
        finally:
            pending: list[Tick] = []
            with self._lock:
                self._reconciling.discard(key)
                pending = self._pending_ticks.pop(key, [])
            # replay pending ticks in order; they may include the tick that triggered the gap
            for tick in pending:
                await self._ingest_interval(tick, gap.interval)

    def _degraded_reason_for_gap(self, gap: GapDetected) -> str | None:
        step = INTERVAL_MS[gap.interval]
        with self._lock:
            for bucket in range(gap.expected_bucket_start_ms, gap.actual_bucket_start_ms, step):
                reason = self._degraded.get((gap.symbol, gap.interval, bucket))
                if reason:
                    return reason
        return None

    async def _reconcile_gap(self, gap: GapDetected) -> None:
        """Fetch missing window from Phase 1 history and record closed buckets.

        If reconciliation fails, mark the missing buckets degraded. Never emit a
        carried-forward close.
        """
        start_iso = iso_from_ms(gap.expected_bucket_start_ms)
        end_iso = iso_from_ms(gap.actual_bucket_start_ms)
        try:
            # run sync provider registry in a thread to avoid blocking the event loop
            result = await asyncio.to_thread(
                self.provider_registry.get_history,
                gap.symbol,
                gap.interval,
                None,
                start_iso,
                end_iso,
                None,
            )
        except Exception as exc:
            self._mark_degraded_range(gap, f"reconciliation_error:{type(exc).__name__}")
            return

        status = str(result.get("status"))
        candles = result.get("candles") if isinstance(result.get("candles"), list) else []
        if status != "ok" or not candles:
            reason = str(result.get("reason") or f"reconciliation_{status}")
            self._mark_degraded_range(gap, reason)
            return

        expected = set(range(gap.expected_bucket_start_ms, gap.actual_bucket_start_ms, INTERVAL_MS[gap.interval]))
        seen: set[int] = set()
        for item in candles:
            if not isinstance(item, dict):
                continue
            t = item.get("t")
            if not isinstance(t, str):
                continue
            try:
                ts = datetime.fromisoformat(t.replace("Z", "+00:00")).astimezone(timezone.utc)
                bucket = bucket_start_ms(int(ts.timestamp() * 1000), gap.interval)
            except Exception:
                continue
            if bucket in expected:
                seen.add(bucket)
                self.builder.mark_closed_bucket(gap.symbol, gap.interval, bucket)

        missing = sorted(expected - seen)
        if missing:
            # Partial reconciliation: mark only missing buckets degraded; do not fabricate.
            with self._lock:
                for bucket in missing:
                    self._degraded[(gap.symbol, gap.interval, bucket)] = "reconciliation_missing_bucket"
            logger.warning(
                "candle_gap_partially_reconciled symbol=%s interval=%s missing=%d fabricated=false",
                gap.symbol,
                gap.interval,
                len(missing),
            )
        else:
            logger.info(
                "candle_gap_reconciled symbol=%s interval=%s buckets=%d",
                gap.symbol,
                gap.interval,
                len(seen),
            )

    def _mark_degraded_range(self, gap: GapDetected, reason: str) -> None:
        step = INTERVAL_MS[gap.interval]
        with self._lock:
            for bucket in range(gap.expected_bucket_start_ms, gap.actual_bucket_start_ms, step):
                self._degraded[(gap.symbol, gap.interval, bucket)] = reason
        # Advance builder's last-closed marker past the degraded window so we don't
        # re-detect the same gap forever. Bookkeeping ONLY: no candle emitted, no
        # carried-forward close. The degraded map remains the source of truth.
        barrier = gap.actual_bucket_start_ms - step
        if barrier >= gap.expected_bucket_start_ms:
            self.builder.mark_closed_bucket(gap.symbol, gap.interval, barrier)
        logger.warning(
            "candle_gap_marked_degraded symbol=%s interval=%s reason=%s fabricated=false",
            gap.symbol,
            gap.interval,
            reason,
        )

    async def _publish_events(self, events: list[CandleEvent]) -> None:
        for event in events:
            await self.publisher.publish_candle_event(event)
            # Roll up closed 1m bars into higher TFs.
            if event.type == "candle_close" and event.candle.interval == "1m":
                rollups = self.rollup.ingest_closed_1m(event.candle)
                for rollup_event in rollups:
                    await self.publisher.publish_candle_event(rollup_event)

    async def reconcile_active_symbols(self) -> None:
        """Reconnect hook: reconcile a recent window for active subscribed symbols.

        Uses the Phase 1 history endpoint via ProviderRegistry. Missing/failed
        reconciliation marks buckets degraded; never fabricates candles.
        """
        symbols = self._active_symbols_provider() if self._active_symbols_provider else []
        if not symbols:
            return
        lookback = {
            "1m": 60 * 60 * 1000,          # 1h
            "5m": 6 * 60 * 60 * 1000,      # 6h
            "15m": 24 * 60 * 60 * 1000,    # 1d
            "30m": 2 * 24 * 60 * 60 * 1000,
            "1h": 7 * 24 * 60 * 60 * 1000,
            "4h": 14 * 24 * 60 * 60 * 1000,
            "1d": 30 * 24 * 60 * 60 * 1000,
            "1w": 180 * 24 * 60 * 60 * 1000,
        }
        now_ms = int(datetime.now(timezone.utc).timestamp() * 1000)
        for symbol in symbols:
            for interval, ms in lookback.items():
                end_bucket = bucket_start_ms(now_ms, interval)
                start_bucket = bucket_start_ms(now_ms - ms, interval)
                start = iso_from_ms(start_bucket)
                end = iso_from_ms(end_bucket)
                try:
                    result = await asyncio.to_thread(self.provider_registry.get_history, symbol, interval, None, start, end, None)
                except Exception:
                    # Mark the whole window degraded for this key.
                    gap = GapDetected(symbol, interval, start_bucket, end_bucket, None)
                    self._mark_degraded_range(gap, "reconnect_reconciliation_error")
                    continue
                if str(result.get("status")) != "ok" or not isinstance(result.get("candles"), list):
                    gap = GapDetected(symbol, interval, start_bucket, end_bucket, None)
                    self._mark_degraded_range(gap, str(result.get("reason") or "reconnect_reconciliation_failed"))
                    continue
                for item in result["candles"]:
                    if not isinstance(item, dict) or not isinstance(item.get("t"), str):
                        continue
                    try:
                        ts = datetime.fromisoformat(item["t"].replace("Z", "+00:00")).astimezone(timezone.utc)
                        bucket = bucket_start_ms(int(ts.timestamp() * 1000), interval)
                        if start_bucket <= bucket < end_bucket:
                            self.builder.mark_closed_bucket(symbol, interval, bucket)
                    except Exception:
                        continue

    def status(self) -> dict[str, Any]:
        with self._lock:
            degraded_count = len(self._degraded)
            reconciling = [f"{s}:{i}" for s, i in sorted(self._reconciling)]
        return {
            "intervals": list(CANONICAL_INTERVALS),
            "rollups": dict(ROLLUP_SOURCES),
            "degradedBuckets": degraded_count,
            "reconciling": reconciling,
            "channels": {
                "close": "market:candle:{SYMBOL}:{INTERVAL}",
                "update": "market:candle:live:{SYMBOL}:{INTERVAL}",
            },
        }

    async def close(self) -> None:
        await self.publisher.close()
