"""Finnhub single-connection upstream ingest manager.

One persistent WebSocket connection PER PROVIDER. Symbol subscriptions are
reference-counted by the SubscriptionRegistry: N watchers => 1 upstream subscribe.

Honesty/robustness rules:
- reconnect with exponential backoff + jitter
- on reconnect, re-subscribe all currently-watched symbols
- log gaps (disconnect->reconnect window); NEVER fabricate ticks for gaps
- every emitted tick carries source + delayed_flag (Finnhub free tier is delayed)
- provider down => health surfaced, no invented prices
"""
from __future__ import annotations

import asyncio
import json
import logging
import random
from dataclasses import dataclass
from datetime import datetime, timezone
from typing import Any, Awaitable, Callable, Protocol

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
    provider: str
    state: str = "down"  # connected | reconnecting | down
    last_tick_ts: str | None = None
    last_message_ts: str | None = None
    last_connect_ts: str | None = None
    last_disconnect_ts: str | None = None
    reconnect_attempts: int = 0
    subscriptions: int = 0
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
            "activeSubscriptions": self.subscriptions,
            "lastError": self.last_error,
        }


def _utc_now_iso() -> str:
    return datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


class FinnhubStreamManager:
    def __init__(
        self,
        *,
        api_key: str,
        registry: SubscriptionRegistry,
        publisher: TickPublisher,
        ws_factory: WebSocketFactory | None = None,
        base_url: str = "wss://ws.finnhub.io",
        delayed_flag: bool = True,
        backoff_base_seconds: float = 0.5,
        backoff_max_seconds: float = 30.0,
        jitter_ratio: float = 0.2,
        name: str = "finnhub",
        on_reconnected: Callable[[], Awaitable[None]] | None = None,
    ) -> None:
        self.api_key = (api_key or "").strip()
        self.registry = registry
        self.publisher = publisher
        self._ws_factory = ws_factory or self._default_ws_factory
        self.base_url = base_url.rstrip("/")
        self.delayed_flag = bool(delayed_flag)
        self.backoff_base_seconds = backoff_base_seconds
        self.backoff_max_seconds = backoff_max_seconds
        self.jitter_ratio = jitter_ratio
        self.name = name
        self._on_reconnected = on_reconnected

        self.health = ProviderHealth(provider=name)
        self._ws: WebSocketLike | None = None
        self._run_task: asyncio.Task[None] | None = None
        self._stop = asyncio.Event()
        self._send_lock = asyncio.Lock()
        self._connected = asyncio.Event()

    @staticmethod
    async def _default_ws_factory(url: str) -> WebSocketLike:
        import websockets  # type: ignore

        # websockets.connect() is an async context manager in some versions; support both.
        conn = websockets.connect(url, ping_interval=20, ping_timeout=20, max_queue=1024)
        if hasattr(conn, "__await__"):
            return await conn  # type: ignore[return-value]
        return conn  # pragma: no cover

    @property
    def ws_url(self) -> str:
        # Token is in URL by Finnhub contract; NEVER log this URL.
        return f"{self.base_url}?token={self.api_key}"

    async def start(self) -> None:
        if self._run_task and not self._run_task.done():
            return
        self._stop.clear()
        self._run_task = asyncio.create_task(self._run_loop(), name=f"{self.name}-stream")

    async def stop(self) -> None:
        self._stop.set()
        ws = self._ws
        self._ws = None
        if ws is not None:
            try:
                await ws.close()
            except Exception:
                pass
        if self._run_task:
            self._run_task.cancel()
            try:
                await self._run_task
            except asyncio.CancelledError:
                pass
            except Exception:
                pass
        self.health.state = "down"
        self._connected.clear()

    async def subscribe(self, symbols: list[str]) -> dict[str, Any]:
        newly_active = self.registry.subscribe(symbols, provider=self.name)
        self.health.subscriptions = len(self.registry.active_symbols(provider=self.name))
        # Only send upstream subscribes for newly-active symbols (refcount 0->1).
        if self._ws is not None and self.health.state == "connected":
            for symbol in newly_active:
                await self._send_subscribe(symbol)
        await self._ensure_running_if_needed()
        return {"subscribed": newly_active, "active": self.registry.active_symbols(provider=self.name)}

    async def unsubscribe(self, symbols: list[str]) -> dict[str, Any]:
        newly_inactive = self.registry.unsubscribe(symbols, provider=self.name)
        self.health.subscriptions = len(self.registry.active_symbols(provider=self.name))
        if self._ws is not None and self.health.state == "connected":
            for symbol in newly_inactive:
                await self._send_unsubscribe(symbol)
        if not self.registry.active_symbols(provider=self.name):
            # Last watcher gone: unsubscribe completed; connection may idle-close.
            await self.stop()
        return {"unsubscribed": newly_inactive, "active": self.registry.active_symbols(provider=self.name)}

    async def _ensure_running_if_needed(self) -> None:
        if self.registry.active_symbols(provider=self.name) and self.api_key:
            await self.start()
        elif not self.api_key:
            self.health.state = "down"
            self.health.last_error = "missing_api_key"

    async def _send_json(self, payload: dict[str, Any]) -> None:
        ws = self._ws
        if ws is None:
            return
        async with self._send_lock:
            await ws.send(json.dumps(payload, separators=(",", ":")))

    async def _send_subscribe(self, symbol: str) -> None:
        await self._send_json({"type": "subscribe", "symbol": symbol})
        logger.info("upstream_subscribe provider=%s symbol=%s", self.name, symbol)

    async def _send_unsubscribe(self, symbol: str) -> None:
        await self._send_json({"type": "unsubscribe", "symbol": symbol})
        logger.info("upstream_unsubscribe provider=%s symbol=%s", self.name, symbol)

    async def _resubscribe_all(self) -> None:
        symbols = self.registry.active_symbols(provider=self.name)
        for symbol in symbols:
            await self._send_subscribe(symbol)
        if symbols:
            logger.info("upstream_resubscribe_complete provider=%s count=%d", self.name, len(symbols))

    def _next_backoff(self, attempt: int) -> float:
        base = min(self.backoff_max_seconds, self.backoff_base_seconds * (2 ** max(0, attempt - 1)))
        jitter = base * self.jitter_ratio
        return max(0.0, base + random.uniform(-jitter, jitter))

    async def _run_loop(self) -> None:
        attempt = 0
        while not self._stop.is_set():
            if not self.registry.active_symbols(provider=self.name):
                self.health.state = "down"
                return
            if not self.api_key:
                self.health.state = "down"
                self.health.last_error = "missing_api_key"
                return
            attempt += 1
            self.health.state = "reconnecting" if self.health.last_connect_ts else "reconnecting"
            self.health.reconnect_attempts = attempt
            try:
                # Never log ws_url (contains token).
                logger.info("stream_connecting provider=%s attempt=%d", self.name, attempt)
                ws = await self._ws_factory(self.ws_url)
                self._ws = ws
                self.health.state = "connected"
                self.health.last_connect_ts = _utc_now_iso()
                self.health.last_error = None
                self._connected.set()
                reconnected = attempt > 1
                if reconnected:
                    logger.warning(
                        "stream_reconnected provider=%s attempt=%d last_tick_ts=%s gap_logged=true fabricated_ticks=false",
                        self.name,
                        attempt,
                        self.health.last_tick_ts,
                    )
                reconnect_attempt = attempt
                attempt = 0
                self.health.reconnect_attempts = 0
                await self._resubscribe_all()
                if reconnected and self._on_reconnected is not None:
                    # Reconnect reconciliation hook: caller must fetch missing windows and
                    # mark gaps degraded on failure. No ticks are fabricated here.
                    try:
                        await self._on_reconnected()
                    except Exception:
                        logger.exception("stream_reconnect_hook_failed provider=%s attempt=%d", self.name, reconnect_attempt)
                await self._read_loop(ws)
            except asyncio.CancelledError:
                raise
            except Exception as exc:
                self.health.last_error = type(exc).__name__
                logger.warning("stream_disconnected provider=%s error_type=%s", self.name, type(exc).__name__)
            finally:
                was_connected = self.health.state == "connected" or self._connected.is_set()
                self._connected.clear()
                self._ws = None
                if was_connected or self.health.last_connect_ts:
                    self.health.last_disconnect_ts = _utc_now_iso()
                    # Gap is logged; no synthetic ticks are emitted.
                    logger.warning(
                        "stream_gap_detected provider=%s last_tick_ts=%s disconnect_ts=%s fabricated_ticks=false",
                        self.name,
                        self.health.last_tick_ts,
                        self.health.last_disconnect_ts,
                    )
                if self._stop.is_set() or not self.registry.active_symbols(provider=self.name):
                    self.health.state = "down"
                    return
                self.health.state = "reconnecting"
                delay = self._next_backoff(max(1, attempt))
                logger.info("stream_reconnect_scheduled provider=%s delay_seconds=%.2f", self.name, delay)
                try:
                    await asyncio.wait_for(self._stop.wait(), timeout=delay)
                except asyncio.TimeoutError:
                    pass
        self.health.state = "down"

    async def _read_loop(self, ws: WebSocketLike) -> None:
        async for raw in ws:
            if self._stop.is_set():
                return
            self.health.last_message_ts = _utc_now_iso()
            await self._handle_message(raw)

    async def _handle_message(self, raw: Any) -> None:
        try:
            message = json.loads(raw) if isinstance(raw, (str, bytes, bytearray)) else raw
        except Exception:
            logger.debug("stream_invalid_json provider=%s", self.name)
            return
        if not isinstance(message, dict):
            return
        msg_type = message.get("type")
        if msg_type == "trade":
            data = message.get("data")
            if not isinstance(data, list):
                return
            for trade in data:
                if not isinstance(trade, dict):
                    continue
                try:
                    tick = Tick.from_finnhub_trade(trade, delayed_flag=self.delayed_flag)
                except Exception:
                    logger.debug("stream_invalid_trade provider=%s", self.name)
                    continue
                self.health.last_tick_ts = _utc_now_iso()
                await self.publisher.publish_tick(tick)
            return
        # ping/other control messages: ignore (no fabricated ticks).
        return
