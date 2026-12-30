from __future__ import annotations

import json
import logging
from typing import Any, Protocol

from .models import CandleEvent

logger = logging.getLogger(__name__)


class CandlePublisher(Protocol):
    async def publish_candle_event(self, event: CandleEvent) -> None: ...
    async def close(self) -> None: ...


class NullCandlePublisher:
    async def publish_candle_event(self, event: CandleEvent) -> None:
        return None

    async def close(self) -> None:
        return None


class RedisCandlePublisher:
    def __init__(self, redis: Any) -> None:
        self._redis = redis

    @classmethod
    def from_url(cls, url: str) -> "RedisCandlePublisher":
        import redis.asyncio as redis_asyncio  # type: ignore

        return cls(redis_asyncio.from_url(url, decode_responses=True))

    async def publish_candle_event(self, event: CandleEvent) -> None:
        payload = json.dumps(event.to_dict(), separators=(",", ":"))
        await self._redis.publish(event.channel, payload)

    async def close(self) -> None:
        try:
            await self._redis.aclose()
        except Exception:
            logger.debug("redis_candle_close_failed", exc_info=True)
