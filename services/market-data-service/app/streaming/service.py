"""Streaming service wiring for the market-data process.

Owns one upstream connection manager per provider (Finnhub now). Redis is optional:
if REDIS_URL is unset, ticks are normalized but not published (no fake live claims).
"""
from __future__ import annotations

import logging
import os
from typing import Any, Awaitable, Callable

from .finnhub_ws import FinnhubStreamManager
from .models import Tick
from .redis_bus import NullTickPublisher, RedisTickPublisher, TickPublisher
from .registry import SubscriptionRegistry

logger = logging.getLogger(__name__)


class _FanoutTickPublisher:
    """Publishes ticks to Redis (if configured) and also forwards to an in-process hook."""

    def __init__(self, inner: TickPublisher, on_tick: Callable[[Tick], Awaitable[None]] | None = None) -> None:
        self._inner = inner
        self._on_tick = on_tick

    async def publish_tick(self, tick: Tick) -> None:
        await self._inner.publish_tick(tick)
        if self._on_tick is not None:
            try:
                await self._on_tick(tick)
            except Exception:
                logger.exception("streaming_tick_hook_failed symbol=%s", tick.symbol)

    async def close(self) -> None:
        await self._inner.close()


class StreamingService:
    def __init__(self, on_tick: Callable[[Tick], Awaitable[None]] | None = None) -> None:
        self.registry = SubscriptionRegistry()
        inner = self._build_publisher()
        self.publisher: TickPublisher = _FanoutTickPublisher(inner, on_tick=on_tick)
        self._redis_configured = not isinstance(inner, NullTickPublisher)
        self.finnhub = FinnhubStreamManager(
            api_key=os.environ.get("FINNHUB_API_KEY", ""),
            registry=self.registry,
            publisher=self.publisher,
            base_url=os.environ.get("FINNHUB_WS_URL", "wss://ws.finnhub.io"),
            delayed_flag=os.environ.get("FINNHUB_STREAM_DELAYED", "true").lower() != "false",
        )

    @staticmethod
    def _build_publisher() -> TickPublisher:
        url = (os.environ.get("REDIS_URL") or "").strip()
        if not url:
            logger.info("streaming_redis_disabled reason=REDIS_URL_not_set")
            return NullTickPublisher()
        try:
            return RedisTickPublisher.from_url(url)
        except Exception:
            logger.exception("streaming_redis_init_failed")
            return NullTickPublisher()

    async def subscribe(self, symbols: list[str], provider: str = "finnhub") -> dict[str, Any]:
        provider = (provider or "finnhub").strip().lower()
        if provider != "finnhub":
            return {"error": "unsupported_provider", "provider": provider, "active": self.registry.active_symbols()}
        result = await self.finnhub.subscribe(symbols)
        return {"provider": provider, **result, "health": self.finnhub.health.to_dict()}

    async def unsubscribe(self, symbols: list[str], provider: str = "finnhub") -> dict[str, Any]:
        provider = (provider or "finnhub").strip().lower()
        if provider != "finnhub":
            return {"error": "unsupported_provider", "provider": provider, "active": self.registry.active_symbols()}
        result = await self.finnhub.unsubscribe(symbols)
        return {"provider": provider, **result, "health": self.finnhub.health.to_dict()}

    def status(self) -> dict[str, Any]:
        return {
            "streaming": True,
            "providers": [self.finnhub.health.to_dict()],
            "subscriptions": self.registry.snapshot(),
            "redis": "configured" if self._redis_configured else "not_configured",
            "channels": {"perSymbol": "market:tick:{SYMBOL}", "fanout": "market:tick:all"},
        }

    async def close(self) -> None:
        await self.finnhub.stop()
        await self.publisher.close()
