"""Tiny Redis subscriber smoke for Phase 2.

Usage (no secrets required):
  REDIS_URL=redis://localhost:6379/0 python scripts/redis_tick_smoke.py --symbol AAPL

Subscribes to market:tick:{SYMBOL} and market:tick:all and prints normalized
tick fields including source + delayed_flag. Does not fabricate ticks.
"""
from __future__ import annotations

import argparse
import asyncio
import json
import os

from redis import asyncio as redis_asyncio


async def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--symbol", default="AAPL")
    parser.add_argument("--redis-url", default=os.environ.get("REDIS_URL", "redis://localhost:6379/0"))
    args = parser.parse_args()

    symbol = args.symbol.strip().upper()
    channels = [f"market:tick:{symbol}", "market:tick:all"]
    client = redis_asyncio.from_url(args.redis_url, decode_responses=True)
    pubsub = client.pubsub()
    await pubsub.subscribe(*channels)
    print(f"subscribed channels={channels} (no real secrets)")
    try:
        async for message in pubsub.listen():
            if message.get("type") != "message":
                continue
            payload = json.loads(message["data"])
            print(
                json.dumps(
                    {
                        "channel": message["channel"],
                        "symbol": payload.get("symbol"),
                        "price": payload.get("price"),
                        "source": payload.get("source"),
                        "delayed_flag": payload.get("delayed_flag"),
                        "ts_utc_ms": payload.get("ts_utc_ms"),
                    }
                )
            )
    finally:
        await pubsub.close()
        await client.aclose()


if __name__ == "__main__":
    asyncio.run(main())
