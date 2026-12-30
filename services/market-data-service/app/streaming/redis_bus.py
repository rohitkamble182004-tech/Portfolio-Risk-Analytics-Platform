"""Redis pub/sub publishing for normalized ticks.

Channel contract (Phase 2):
- per-symbol: market:tick:{SYMBOL}
- fan-out:    market:tick:all

Payload is a JSON object with source + delayed_flag (never "live" for delayed feeds).
No candle aggregation, no replay (pub/sub chosen; Streams would add replay but are
not required for this phase).
"""
from __future__ import annotations

import json
import logging
from typing import Any, Protocol

from .models import Tick

logger = logging.getLogger(__name__)

SYMBOL_CHANNEL_PREFIX = "market:tick:"
ALL_CHANNEL = "market:tick:all"


def symbol_channel(symbol: str) -> str:
    return f"{SYMBOL_CHANNEL_PREFIX}{symbol.upper()}"


class TickPublisher(Protocol):
    async def publish_tick(self, tick: Tick) -> None: ...

    async def close(self) -> None: ...


class NullTickPublisher:
    """Used when REDIS_URL is not configured; keeps streaming usable in tests/dev."""

    async def publish_tick(self, tick: Tick) -> None:  # pragma: no cover - trivial
        logger.debug("tick_dropped_no_redis symbol=%s", tick.symbol)

    async def close(self) -> None:  # pragma: no cover - trivial
        return None


class RedisTickPublisher:
    def __init__(self, redis: Any, *, all_channel: str = ALL_CHANNEL) -> None:
        self._redis = redis
        self._all_channel = all_channel

    @classmethod
    def from_url(cls, url: str) -> "RedisTickPublisher":
        # Imported lazily so the service still runs without redis installed unless used.
        import redis.asyncio as redis_asyncio  # type: ignore

        client = redis_asyncio.from_url(url, decode_responses=True)
        return cls(client)

    async def publish_tick(self, tick: Tick) -> None:
        payload = json.dumps(tick.to_dict(), separators=(",", ":"))
        # Publish to per-symbol channel and the fan-out channel.
        await self._redis.publish(symbol_channel(tick.symbol), payload)
        await self._redis.publish(self._all_channel, payload)

    async def close(self) -> None:
        try:
            await self._redis.aclose()
        except Exception:
            logger.debug("redis_close_failed", exc_info=True)
