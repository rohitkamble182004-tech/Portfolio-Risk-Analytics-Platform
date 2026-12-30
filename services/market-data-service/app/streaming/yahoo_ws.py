"""Yahoo research-only stream manager (yfinance AsyncWebSocket).

OPTIONAL and disabled by default. Enabled only when the research flag is on.
Never selectable for production/paid tiers. Emits source=yahoo-research.

yfinance `day_volume` is cumulative for the day: convert to per-tick deltas,
clamp at >= 0, reset on day rollover.
"""
from __future__ import annotations

import asyncio
import logging
import random
from dataclasses import dataclass, field
from datetime import datetime, timezone
from typing import Any, Awaitable, Callable

from .models import Tick
from .redis_bus import TickPublisher
from .registry import SubscriptionRegistry

logger = logging.getLogger(__name__)


@dataclass
class ProviderHealth:
    provider: str = "yahoo-research"
    state: str = "disconnected"  # disconnected | connecting | connected | degraded | down | disabled
    last_tick_ts: str | None = None
    last_message_ts: str | None = None
    last_connect_ts: str | None = None
    last_disconnect_ts: str | None = None
    reconnect_attempts: int = 0
    active_subscriptions: int = 0
    last_error: str | None = None
    research_only: bool = True

    def to_dict(self) -> dict[str, Any]:
        return {
            "provider": self.provider,
            "state": self.state,
            "lastTickTs": self.last_tick_ts,
            "lastMessageTs": self.last_message_ts,
            "lastConnectTs": self.last_connect_ts,
            "lastDisconnectTs": self.last_disconnect_ts,
            "reconnectAttempts": self.reconnect_attempts,
            "activeSubscriptions": self.active_subscriptions,
            "lastError": self.last_error,
            "researchOnly": self.research_only,
        }


def _utc_now_iso() -> str:
    return datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


def _day_key(ts_utc_ms: int) -> str:
    return datetime.fromtimestamp(ts_utc_ms / 1000, tz=timezone.utc).strftime("%Y-%m-%d")


@dataclass
class YahooVolumeDeltaTracker:
    """Converts cumulative day_volume to per-tick deltas.

    - delta = max(day_volume - last_day_volume, 0)
    - reset on UTC day rollover (or if symbol/day changes)
    """

    _last: dict[str, tuple[str, float]] = field(default_factory=dict)

    def delta(self, symbol: str, ts_utc_ms: int, day_volume: float | None) -> float:
        sym = (symbol or "").strip().upper()
        dv = float(day_volume or 0.0)
        if dv < 0:
            dv = 0.0
        day = _day_key(ts_utc_ms)
        prev = self._last.get(sym)
        if prev is None or prev[0] != day:
            # first tick of day/symbol: do not invent prior volume; treat as 0 delta
            self._last[sym] = (day, dv)
            return 0.0
        delta = dv - prev[1]
        if delta < 0:
            # reset/rollover anomaly; clamp, never emit negative
            delta = 0.0
        self._last[sym] = (day, dv)
        return float(delta)


class YahooResearchStreamManager:
    """Maintains one upstream yfinance AsyncWebSocket connection (research-only)."""

    def __init__(
        self,
        publisher: TickPublisher,
        registry: SubscriptionRegistry | None = None,
        websocket_factory: Callable[[], Any] | None = None,
        min_backoff_seconds: float = 1.0,
        max_backoff_seconds: float = 30.0,
    ) -> None:
        self.publisher = publisher
        self.registry = registry or SubscriptionRegistry()
        self._websocket_factory = websocket_factory
        self.min_backoff_seconds = min_backoff_seconds
        self.max_backoff_seconds = max_backoff_seconds

        self.health = ProviderHealth()
        self._run_task: asyncio.Task[None] | None = None
        self._stop_event = asyncio.Event()
        self._connected_event = asyncio.Event()
        self._gap_logged = False
        self._on_reconnected: Callable[[list[str]], Awaitable[None]] | None = None
        self._volume = YahooVolumeDeltaTracker()

    @property
    def active_subscriptions(self) -> list[str]:
        return self.registry.active_symbols(provider="yahoo-research")

    async def start(self) -> None:
        if self._run_task and not self._run_task.done():
            return
        self._stop_event.clear()
        self._run_task = asyncio.create_task(self._run_loop(), name="yahoo-research-stream")

    async def stop(self) -> None:
        self._stop_event.set()
        if self._run_task:
            self._run_task.cancel()
            try:
                await self._run_task
            except asyncio.CancelledError:
                pass
        self.health.state = "disconnected"
        self._connected_event.clear()

    async def wait_connected(self, timeout: float = 2.0) -> bool:
        try:
            await asyncio.wait_for(self._connected_event.wait(), timeout=timeout)
            return True
        except asyncio.TimeoutError:
            return False

    async def subscribe(self, symbols: list[str]) -> dict[str, Any]:
        newly = self.registry.subscribe([s.strip().upper() for s in symbols if s and s.strip()], provider="yahoo-research")
        self.health.active_subscriptions = len(self.active_subscriptions)
        if newly:
            await self.start()
            await self.wait_connected(timeout=2.0)
        return {"subscribed": newly, "active": self.active_subscriptions}

    async def unsubscribe(self, symbols: list[str]) -> dict[str, Any]:
        removed = self.registry.unsubscribe([s.strip().upper() for s in symbols if s and s.strip()], provider="yahoo-research")
        self.health.active_subscriptions = len(self.active_subscriptions)
        if not self.active_subscriptions:
            await self.stop()
        return {"unsubscribed": removed, "active": self.active_subscriptions}

    async def close(self) -> None:
        await self.stop()

    async def _run_loop(self) -> None:
        backoff = self.min_backoff_seconds
        while not self._stop_event.is_set():
            if not self.active_subscriptions:
                self.health.state = "disconnected"
                await asyncio.sleep(0.1)
                continue
            self.health.state = "connecting"
            try:
                if self._websocket_factory is not None:
                    ws = self._websocket_factory()
                else:
                    import yfinance as yf  # type: ignore

                    ws = yf.AsyncWebSocket()
                async with ws:
                    self.health.state = "connected"
                    self.health.last_connect_ts = _utc_now_iso()
                    self.health.last_error = None
                    self.health.reconnect_attempts = 0
                    self._connected_event.set()
                    backoff = self.min_backoff_seconds

                    active = self.active_subscriptions
                    if active:
                        logger.info("yahoo_research_resubscribe_on_connect count=%s symbols=%s", len(active), active)
                        await ws.subscribe(active)
                    if self._gap_logged and self._on_reconnected is not None:
                        try:
                            await self._on_reconnected(active)
                        except Exception:
                            logger.exception("yahoo_research_reconnect_reconcile_failed")
                    self._gap_logged = False

                    await ws.listen(self._on_message)
            except asyncio.CancelledError:
                raise
            except Exception as exc:
                self.health.state = "degraded"
                self.health.last_disconnect_ts = _utc_now_iso()
                self.health.last_error = type(exc).__name__
                self.health.reconnect_attempts += 1
                self._connected_event.clear()
                if not self._gap_logged:
                    logger.warning(
                        "yahoo_research_stream_gap disconnected_at=%s reconnect_attempt=%s fabricated_ticks=false",
                        self.health.last_disconnect_ts,
                        self.health.reconnect_attempts,
                    )
                    self._gap_logged = True
                sleep_for = backoff + random.uniform(0, backoff / 2)
                logger.warning("yahoo_research_reconnect_in seconds=%.2f error=%s", sleep_for, self.health.last_error)
                await asyncio.sleep(sleep_for)
                backoff = min(self.max_backoff_seconds, backoff * 2)
            finally:
                self._connected_event.clear()

    def _on_message(self, message: dict[str, Any]) -> None:
        # yfinance AsyncWebSocket.listen may call sync callback.
        try:
            self.health.last_message_ts = _utc_now_iso()
            symbol = str(message.get("id") or "").upper()
            ts_ms = int(message.get("time") or 0)
            if ts_ms < 10_000_000_000:
                ts_ms *= 1000
            day_volume = message.get("day_volume")
            delta = self._volume.delta(symbol, ts_ms, float(day_volume) if day_volume is not None else None)
            tick = Tick.from_yahoo_trade(message, volume_delta=delta, delayed_flag=True)
            self.health.last_tick_ts = datetime.fromtimestamp(tick.ts_utc_ms / 1000, tz=timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
            # schedule publish on loop
            try:
                loop = asyncio.get_running_loop()
                loop.create_task(self.publisher.publish_tick(tick))
            except RuntimeError:
                # no loop; ignore safely
                return
        except Exception:
            logger.debug("yahoo_research_message_ignored", exc_info=True)
