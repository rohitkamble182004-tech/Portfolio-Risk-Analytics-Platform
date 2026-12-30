"""Streaming service wiring for the market-data process.

Owns one upstream connection manager per provider (Finnhub now). Redis is optional:
if REDIS_URL is unset, ticks are normalized but not published (no fake live claims).
"""
from __future__ import annotations

import logging
import os
from typing import Any

from .finnhub_ws import FinnhubStreamManager
from .redis_bus import NullTickPublisher, RedisTickPublisher, TickPublisher
from .registry import SubscriptionRegistry

logger = logging.getLogger(__name__)


class StreamingService:
    def __init__(self) -> None:
        self.registry = SubscriptionRegistry()
        self.publisher: TickPublisher = self._build_publisher()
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
            "redis": "configured" if not isinstance(self.publisher, NullTickPublisher) else "not_configured",
            "channels": {"perSymbol": "market:tick:{SYMBOL}", "fanout": "market:tick:all"},
        }

    async def close(self) -> None:
        await self.finnhub.stop()
        await self.publisher.close()
