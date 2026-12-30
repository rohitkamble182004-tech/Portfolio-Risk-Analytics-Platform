"""Binance single-connection public market-data stream manager.

One persistent WebSocket connection PER PROVIDER. Symbol subscriptions are
reference-counted by the SubscriptionRegistry: N watchers => 1 upstream subscribe.

Honesty/robustness rules:
- reconnect with exponential backoff + jitter
- on reconnect, re-subscribe all currently-watched symbols
- log gaps (disconnect->reconnect window); NEVER fabricate ticks for gaps
- every emitted tick carries source + delayed_flag (Binance trade stream is real-time)
- provider down => health surfaced, no invented prices
- no API key (public market-data endpoint)
"""
from __future__ import annotations

import asyncio
import json
import logging
import random
from dataclasses import dataclass
from datetime import datetime, timezone
from typing import Any, Awaitable, Callable, Protocol

from .binance_symbols import canonical_crypto_symbol, to_binance_stream_symbol
from .models import Tick
from .redis_bus import TickPublisher
from .registry import SubscriptionRegistry

logger = logging.getLogger(__name__)


class WebSocketLike(Protocol):
    async def send(self, message: str) -> None: ...
    def __aiter__(self) -> "WebSocketLike": ...
    async def __anext__(self) -> Any: ...
    async def close(self) -> None: ...


WebSocketFactory = Callable[[str], Awaitable[WebSocketLike]]


@dataclass
class ProviderHealth:
    provider: str = "binance"
    state: str = "disconnected"  # disconnected | connecting | connected | degraded | down
    last_tick_ts: str | None = None
    last_message_ts: str | None = None
    last_connect_ts: str | None = None
    last_disconnect_ts: str | None = None
    reconnect_attempts: int = 0
    active_subscriptions: int = 0
    last_error: str | None = None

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
        }


def _utc_now_iso() -> str:
    return datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


class BinanceStreamManager:
    """Maintains one upstream Binance WS connection and ref-counted symbol subscriptions."""

    def __init__(
        self,
        publisher: TickPublisher,
        registry: SubscriptionRegistry | None = None,
        ws_url: str = "wss://stream.binance.com:9443/ws",
        websocket_factory: WebSocketFactory | None = None,
        min_backoff_seconds: float = 1.0,
        max_backoff_seconds: float = 30.0,
    ) -> None:
        self.publisher = publisher
        self.registry = registry or SubscriptionRegistry()
        self.ws_url = ws_url
        self._websocket_factory = websocket_factory or self._default_factory
        self.min_backoff_seconds = min_backoff_seconds
        self.max_backoff_seconds = max_backoff_seconds

        self.health = ProviderHealth()
        self._ws: WebSocketLike | None = None
        self._run_task: asyncio.Task[None] | None = None
        self._stop_event = asyncio.Event()
        self._connected_event = asyncio.Event()
        self._send_lock = asyncio.Lock()
        self._gap_logged = False
        self._on_reconnected: Callable[[list[str]], Awaitable[None]] | None = None

    @staticmethod
    async def _default_factory(url: str) -> WebSocketLike:
        import websockets  # type: ignore

        # public endpoint; no key
        return await websockets.connect(url, ping_interval=20, ping_timeout=20)

    @property
    def active_subscriptions(self) -> list[str]:
        return self.registry.active_symbols(provider="binance")

    async def start(self) -> None:
        if self._run_task and not self._run_task.done():
            return
        self._stop_event.clear()
        self._run_task = asyncio.create_task(self._run_loop(), name="binance-stream")

    async def stop(self) -> None:
        self._stop_event.set()
        if self._ws is not None:
            try:
                await self._ws.close()
            except Exception:
                pass
        if self._run_task:
            self._run_task.cancel()
            try:
                await self._run_task
            except asyncio.CancelledError:
                pass
        self._ws = None
        self.health.state = "disconnected"
        self._connected_event.clear()

    async def wait_connected(self, timeout: float = 2.0) -> bool:
        try:
            await asyncio.wait_for(self._connected_event.wait(), timeout=timeout)
            return True
        except asyncio.TimeoutError:
            return False

    async def subscribe(self, symbols: list[str]) -> dict[str, Any]:
        canonical = [canonical_crypto_symbol(s) for s in symbols]
        newly = self.registry.subscribe(canonical, provider="binance")
        self.health.active_subscriptions = len(self.active_subscriptions)
        if newly and self._ws is not None and self.health.state == "connected":
            await self._send_subscribe(newly)
        await self._ensure_running_if_needed()
        return {"subscribed": newly, "active": self.active_subscriptions}

    async def unsubscribe(self, symbols: list[str]) -> dict[str, Any]:
        canonical = [canonical_crypto_symbol(s) for s in symbols]
        removed = self.registry.unsubscribe(canonical, provider="binance")
        self.health.active_subscriptions = len(self.active_subscriptions)
        if removed and self._ws is not None and self.health.state == "connected":
            await self._send_unsubscribe(removed)
        if not self.active_subscriptions:
            await self.stop()
        return {"unsubscribed": removed, "active": self.active_subscriptions}

    async def _ensure_running_if_needed(self) -> None:
        if self.active_subscriptions:
            await self.start()
            await self.wait_connected(timeout=2.0)

    async def close(self) -> None:
        await self.stop()

    async def _send_subscribe(self, symbols: list[str]) -> None:
        params = [f"{to_binance_stream_symbol(s)}@trade" for s in symbols]
        if not params:
            return
        payload = {"method": "SUBSCRIBE", "params": params, "id": int(datetime.now(timezone.utc).timestamp() * 1000) % 1_000_000}
        await self._send(payload)
        for symbol in symbols:
            logger.info("binance_subscribed symbol=%s stream=%s", symbol, to_binance_stream_symbol(symbol))

    async def _send_unsubscribe(self, symbols: list[str]) -> None:
        params = [f"{to_binance_stream_symbol(s)}@trade" for s in symbols]
        if not params:
            return
        payload = {"method": "UNSUBSCRIBE", "params": params, "id": int(datetime.now(timezone.utc).timestamp() * 1000) % 1_000_000}
        await self._send(payload)
        for symbol in symbols:
            logger.info("binance_unsubscribed symbol=%s", symbol)

    async def _send(self, payload: dict[str, Any]) -> None:
        if self._ws is None:
            return
        async with self._send_lock:
            await self._ws.send(json.dumps(payload))

    async def _run_loop(self) -> None:
        backoff = self.min_backoff_seconds
        while not self._stop_event.is_set():
            if not self.active_subscriptions:
                self.health.state = "disconnected"
                await asyncio.sleep(0.1)
                continue
            self.health.state = "connecting"
            try:
                ws = await self._websocket_factory(self.ws_url)
                self._ws = ws
                self.health.state = "connected"
                self.health.last_connect_ts = _utc_now_iso()
                self.health.last_error = None
                self.health.reconnect_attempts = 0
                self._connected_event.set()
                backoff = self.min_backoff_seconds

                # re-subscribe all currently watched symbols on every (re)connect
                active = self.active_subscriptions
                if active:
                    logger.info("binance_resubscribe_on_connect count=%s symbols=%s", len(active), active)
                    await self._send_subscribe(active)
                if self._gap_logged and self._on_reconnected is not None:
                    # Gap was logged at disconnect; reconcile via Phase 1 history (no fabricated ticks).
                    try:
                        await self._on_reconnected(active)
                    except Exception:
                        logger.exception("binance_reconnect_reconcile_failed")
                self._gap_logged = False

                async for raw in ws:
                    self.health.last_message_ts = _utc_now_iso()
                    await self._handle_message(raw)
            except asyncio.CancelledError:
                raise
            except Exception as exc:
                self.health.state = "degraded"
                self.health.last_disconnect_ts = _utc_now_iso()
                self.health.last_error = type(exc).__name__
                self.health.reconnect_attempts += 1
                self._connected_event.clear()
                self._ws = None
                # GAP: disconnected window exists. We log it and never fabricate ticks.
                if not self._gap_logged:
                    logger.warning(
                        "binance_stream_gap disconnected_at=%s reconnect_attempt=%s fabricated_ticks=false",
                        self.health.last_disconnect_ts,
                        self.health.reconnect_attempts,
                    )
                    self._gap_logged = True
                # honor rate-limit style backoff
                sleep_for = backoff + random.uniform(0, backoff / 2)
                logger.warning("binance_reconnect_in seconds=%.2f error=%s", sleep_for, self.health.last_error)
                await asyncio.sleep(sleep_for)
                backoff = min(self.max_backoff_seconds, backoff * 2)
            finally:
                self._connected_event.clear()
                self._ws = None

    async def _handle_message(self, raw: Any) -> None:
        try:
            message = json.loads(raw)
        except Exception:
            return
        if not isinstance(message, dict):
            return
        # subscription ack/error frames
        if "result" in message and "id" in message:
            return
        if message.get("e") == "error" or ("code" in message and "msg" in message and "e" not in message):
            self.health.last_error = str(message.get("msg") or message.get("code") or "binance_error")
            logger.warning("binance_ws_error payload=%s", self.health.last_error)
            return
        if message.get("e") != "trade":
            return
        try:
            tick = Tick.from_binance_trade(message)
        except Exception:
            logger.debug("binance_trade_normalize_failed", exc_info=True)
            return
        self.health.last_tick_ts = datetime.fromtimestamp(tick.ts_utc_ms / 1000, tz=timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
        try:
            await self.publisher.publish_tick(tick)
        except Exception:
            self.health.last_error = "publish_failed"
            logger.exception("binance_publish_failed symbol=%s", tick.symbol)
