"""Phase 2 streaming tests (no real network, no real Redis)."""
from __future__ import annotations

import asyncio
import json

import pytest

from app.streaming.finnhub_ws import FinnhubStreamManager
from app.streaming.models import Tick
from app.streaming.redis_bus import ALL_CHANNEL, symbol_channel
from app.streaming.registry import SubscriptionRegistry


class FakePublisher:
    def __init__(self) -> None:
        self.ticks: list[Tick] = []
        self.events: list[tuple[str, dict]] = []

    async def publish_tick(self, tick: Tick) -> None:
        self.ticks.append(tick)
        self.events.append((symbol_channel(tick.symbol), tick.to_dict()))
        self.events.append((ALL_CHANNEL, tick.to_dict()))

    async def close(self) -> None:
        return None


class FakeWebSocket:
    def __init__(self, name: str, incoming: asyncio.Queue[object]) -> None:
        self.name = name
        self.incoming = incoming
        self.sent: list[dict] = []
        self.closed = False

    async def send(self, message: str) -> None:
        self.sent.append(json.loads(message))

    def __aiter__(self):
        return self

    async def __anext__(self):
        item = await self.incoming.get()
        if item is StopAsyncIteration:
            raise StopAsyncIteration
        if isinstance(item, Exception):
            raise item
        return item

    async def close(self) -> None:
        self.closed = True


class FakeSocketFactory:
    """Records connection attempts and serves scripted websocket sessions."""

    def __init__(self, sessions: list[list[object]] | None = None) -> None:
        self.sessions = list(sessions or [])
        self.sockets: list[FakeWebSocket] = []
        self.urls: list[str] = []
        self.connect_calls = 0

    async def __call__(self, url: str):
        self.connect_calls += 1
        self.urls.append(url)
        messages = self.sessions.pop(0) if self.sessions else []
        queue: asyncio.Queue[object] = asyncio.Queue()
        for msg in messages:
            queue.put_nowait(msg)
        # keep connection open until stop() closes it; read_loop will await.
        ws = FakeWebSocket(name=f"ws-{self.connect_calls}", incoming=queue)
        self.sockets.append(ws)
        return ws


def trade(symbol: str, price: float, ts_ms: int, volume: float = 1.0) -> str:
    return json.dumps({"type": "trade", "data": [{"s": symbol, "p": price, "t": ts_ms, "v": volume}]})


@pytest.mark.asyncio
async def test_two_users_same_symbol_single_upstream_subscription():
    factory = FakeSocketFactory(sessions=[[]])
    publisher = FakePublisher()
    registry = SubscriptionRegistry()
    manager = FinnhubStreamManager(
        api_key="test-token",
        registry=registry,
        publisher=publisher,
        ws_factory=factory,
        backoff_base_seconds=0.01,
        backoff_max_seconds=0.02,
    )

    await manager.subscribe(["AAPL"])  # user 1
    await asyncio.sleep(0.05)
    await manager.subscribe(["AAPL"])  # user 2, same symbol
    await asyncio.sleep(0.05)

    assert factory.connect_calls == 1
    subscribe_msgs = [m for m in factory.sockets[0].sent if m["type"] == "subscribe"]
    assert subscribe_msgs == [{"type": "subscribe", "symbol": "AAPL"}]
    assert registry.count("AAPL") == 2

    await manager.stop()


@pytest.mark.asyncio
async def test_last_watcher_unsubscribes_sends_upstream_unsubscribe_and_stops():
    factory = FakeSocketFactory(sessions=[[]])
    publisher = FakePublisher()
    registry = SubscriptionRegistry()
    manager = FinnhubStreamManager(
        api_key="test-token",
        registry=registry,
        publisher=publisher,
        ws_factory=factory,
        backoff_base_seconds=0.01,
        backoff_max_seconds=0.02,
    )

    await manager.subscribe(["AAPL"])
    await manager.subscribe(["AAPL"])
    await asyncio.sleep(0.05)
    await manager.unsubscribe(["AAPL"])  # one watcher remains
    await asyncio.sleep(0.02)

    ws = factory.sockets[0]
    assert [m for m in ws.sent if m["type"] == "unsubscribe"] == []
    assert manager.health.state in ("connected", "reconnecting")  # still active

    await manager.unsubscribe(["AAPL"])  # last watcher
    await asyncio.sleep(0.05)

    assert [m for m in ws.sent if m["type"] == "unsubscribe"] == [
        {"type": "unsubscribe", "symbol": "AAPL"}
    ]
    assert registry.active_symbols() == []
    assert manager.health.state == "down"
    assert ws.closed is True


@pytest.mark.asyncio
async def test_reconnect_restores_subscriptions_and_gap_is_logged_not_backfilled():
    # Session 1: emits one tick then disconnects. Session 2: emits one tick after reconnect.
    factory = FakeSocketFactory(
        sessions=[
            [trade("AAPL", 100.0, 1_700_000_000_000), RuntimeError("socket dropped")],
            [trade("AAPL", 101.0, 1_700_000_030_000)],
        ]
    )
    publisher = FakePublisher()
    registry = SubscriptionRegistry()
    manager = FinnhubStreamManager(
        api_key="test-token",
        registry=registry,
        publisher=publisher,
        ws_factory=factory,
        backoff_base_seconds=0.01,
        backoff_max_seconds=0.02,
        jitter_ratio=0.0,
    )

    await manager.subscribe(["AAPL"])
    # wait for disconnect + reconnect + second tick
    for _ in range(60):
        if len(publisher.ticks) >= 2 and factory.connect_calls >= 2:
            break
        await asyncio.sleep(0.02)

    assert factory.connect_calls == 2
    # both sessions subscribed to the active symbol
    assert {"type": "subscribe", "symbol": "AAPL"} in factory.sockets[0].sent
    assert {"type": "subscribe", "symbol": "AAPL"} in factory.sockets[1].sent

    # exactly the two real ticks were published; no synthetic gap fill
    assert [t.price for t in publisher.ticks] == [100.0, 101.0]
    assert [t.ts_utc_ms for t in publisher.ticks] == [1_700_000_000_000, 1_700_000_030_000]
    assert all(t.source == "finnhub" and t.delayed_flag is True for t in publisher.ticks)

    # gap was surfaced in health state (disconnect timestamp recorded) not hidden
    assert manager.health.last_disconnect_ts is not None
    assert manager.health.last_tick_ts is not None

    await manager.stop()


@pytest.mark.asyncio
async def test_ticks_published_to_symbol_and_fanout_channels_with_honest_flags():
    factory = FakeSocketFactory(sessions=[[trade("MSFT", 200.5, 1_700_000_000_000, 10)]])
    publisher = FakePublisher()
    registry = SubscriptionRegistry()
    manager = FinnhubStreamManager(
        api_key="test-token",
        registry=registry,
        publisher=publisher,
        ws_factory=factory,
        backoff_base_seconds=0.01,
        backoff_max_seconds=0.02,
    )

    await manager.subscribe(["MSFT"])
    for _ in range(40):
        if publisher.ticks:
            break
        await asyncio.sleep(0.02)

    assert publisher.ticks[0].to_dict() == {
        "symbol": "MSFT",
        "provider": "finnhub",
        "price": 200.5,
        "volume": 10.0,
        "ts_utc_ms": 1_700_000_000_000,
        "source": "finnhub",
        "delayed_flag": True,
    }
    channels = [c for c, _ in publisher.events]
    assert "market:tick:MSFT" in channels
    assert "market:tick:all" in channels

    await manager.stop()
