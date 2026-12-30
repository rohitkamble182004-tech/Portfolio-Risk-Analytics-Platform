"""Phase 6: Binance adapter + Yahoo research stream + routing (no real network)."""
from __future__ import annotations

import asyncio
import json

import pytest

from app.candles.builder import CandleBuilder
from app.streaming.binance_symbols import canonical_crypto_symbol, is_crypto_symbol, to_binance_stream_symbol
from app.streaming.binance_ws import BinanceStreamManager
from app.streaming.models import Tick
from app.streaming.redis_bus import NullTickPublisher
from app.streaming.registry import SubscriptionRegistry
from app.streaming.service import StreamingService
from app.streaming.yahoo_ws import YahooVolumeDeltaTracker


class FakePublisher:
    def __init__(self) -> None:
        self.ticks: list[Tick] = []

    async def publish_tick(self, tick: Tick) -> None:
        self.ticks.append(tick)

    async def close(self) -> None:
        return None


class FakeWebSocket:
    def __init__(self, incoming: asyncio.Queue[object]) -> None:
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
    def __init__(self, sessions: list[list[object]] | None = None) -> None:
        self.sessions = list(sessions or [])
        self.sockets: list[FakeWebSocket] = []
        self.connect_calls = 0

    async def __call__(self, url: str):
        self.connect_calls += 1
        messages = self.sessions.pop(0) if self.sessions else []
        queue: asyncio.Queue[object] = asyncio.Queue()
        for msg in messages:
            queue.put_nowait(msg)
        ws = FakeWebSocket(incoming=queue)
        self.sockets.append(ws)
        return ws


def binance_trade(symbol: str, price: float, qty: float, trade_time_ms: int, trade_id: int) -> str:
    return json.dumps({"e": "trade", "E": trade_time_ms, "s": symbol, "t": trade_id, "p": str(price), "q": str(qty), "T": trade_time_ms, "m": True})


@pytest.mark.asyncio
async def test_binance_two_watchers_single_upstream_subscribe_and_last_unsubscribes():
    factory = FakeSocketFactory(sessions=[[]])
    publisher = FakePublisher()
    registry = SubscriptionRegistry()
    manager = BinanceStreamManager(publisher=publisher, registry=registry, websocket_factory=factory,
                                   min_backoff_seconds=0.01, max_backoff_seconds=0.02)

    await manager.subscribe(["BTC-USD"])  # watcher 1
    await asyncio.sleep(0.05)
    await manager.subscribe(["BTC-USD"])  # watcher 2 same symbol
    await asyncio.sleep(0.05)

    assert factory.connect_calls == 1
    subscribe_msgs = [m for m in factory.sockets[0].sent if m.get("method") == "SUBSCRIBE"]
    assert len(subscribe_msgs) == 1
    assert subscribe_msgs[0]["params"] == ["btcusdt@trade"]
    assert registry.count("BTC-USD", provider="binance") == 2

    await manager.unsubscribe(["BTC-USD"])  # one watcher remains
    await asyncio.sleep(0.02)
    unsub_msgs = [m for m in factory.sockets[0].sent if m.get("method") == "UNSUBSCRIBE"]
    assert unsub_msgs == []

    await manager.unsubscribe(["BTC-USD"])  # last watcher
    await asyncio.sleep(0.05)
    unsub_msgs = [m for m in factory.sockets[0].sent if m.get("method") == "UNSUBSCRIBE"]
    assert len(unsub_msgs) == 1
    assert unsub_msgs[0]["params"] == ["btcusdt@trade"]
    assert registry.active_symbols(provider="binance") == []
    assert manager.health.state == "disconnected"


@pytest.mark.asyncio
async def test_binance_reconnect_restores_subscriptions_and_gap_logged_not_backfilled(caplog):
    factory = FakeSocketFactory(sessions=[
        [binance_trade("BTCUSDT", 100.0, 0.1, 1_700_000_000_000, 1), RuntimeError("socket dropped")],
        [binance_trade("BTCUSDT", 101.0, 0.2, 1_700_000_030_000, 2)],
    ])
    publisher = FakePublisher()
    registry = SubscriptionRegistry()
    manager = BinanceStreamManager(publisher=publisher, registry=registry, websocket_factory=factory,
                                   min_backoff_seconds=0.01, max_backoff_seconds=0.02)
    caplog.set_level("WARNING")

    await manager.subscribe(["BTC-USD"])
    await asyncio.sleep(0.2)
    await manager.stop()

    assert factory.connect_calls >= 2
    all_subs = [m for s in factory.sockets for m in s.sent if m.get("method") == "SUBSCRIBE"]
    assert any(m["params"] == ["btcusdt@trade"] for m in all_subs)
    assert any("fabricated_ticks=false" in r.message for r in caplog.records)
    prices = [t.price for t in publisher.ticks]
    assert 100.0 in prices and 101.0 in prices
    assert len(prices) == 2


@pytest.mark.asyncio
async def test_binance_trade_payload_maps_to_normalized_tick_exact():
    factory = FakeSocketFactory(sessions=[[binance_trade("BTCUSDT", 50000.5, 1.25, 1_700_000_000_123, 999)]])
    publisher = FakePublisher()
    registry = SubscriptionRegistry()
    manager = BinanceStreamManager(publisher=publisher, registry=registry, websocket_factory=factory,
                                   min_backoff_seconds=0.01, max_backoff_seconds=0.02)
    await manager.subscribe(["BTC-USD"])
    await asyncio.sleep(0.05)
    await manager.stop()

    assert len(publisher.ticks) == 1
    tick = publisher.ticks[0]
    assert tick.symbol == "BTC-USD"          # canonical
    assert tick.venue_symbol == "BTCUSDT"    # Binance venue
    assert tick.quote_asset == "USDT"        # USDT != USD
    assert tick.provider == "binance"
    assert tick.source == "binance"
    assert tick.price == 50000.5
    assert tick.volume == 1.25
    assert tick.ts_utc_ms == 1_700_000_000_123
    assert tick.delayed_flag is False
    assert tick.trade_id == "999"


def test_binance_trade_id_dedupe_prevents_double_count():
    msg = binance_trade("BTCUSDT", 10.0, 1.0, 1_700_000_000_000, 77)
    tick = Tick.from_binance_trade(json.loads(msg))
    builder = CandleBuilder()
    events = []
    events.extend(builder.ingest_tick(tick, "1m"))
    events.extend(builder.ingest_tick(tick, "1m"))  # duplicate trade id
    assert len([e for e in events if e.type == "candle_update"]) == 1


def test_binance_symbol_mapping_and_usdt_not_usd():
    assert to_binance_stream_symbol("BTC-USD") == "btcusdt"
    assert to_binance_stream_symbol("BTCUSDT") == "btcusdt"
    assert canonical_crypto_symbol("BTC-USD") == "BTC-USD"
    assert canonical_crypto_symbol("BTCUSDT") == "BTC-USD"  # canonicalized to user-facing form
    assert is_crypto_symbol("BTC-USD") is True
    assert is_crypto_symbol("BTCUSDT") is True
    assert is_crypto_symbol("AAPL") is False


def test_yahoo_cumulative_volume_to_delta_and_rollover():
    tracker = YahooVolumeDeltaTracker()
    # first tick of day -> delta 0 (no prior baseline to invent)
    assert tracker.delta("NVDA", 1_700_000_000_000, 1000) == 0.0
    # cumulative grows
    assert tracker.delta("NVDA", 1_700_000_060_000, 1500) == 500.0
    # same cumulative (no new volume)
    assert tracker.delta("NVDA", 1_700_000_120_000, 1500) == 0.0
    # decreases (anomaly) -> clamped to 0
    assert tracker.delta("NVDA", 1_700_000_180_000, 1400) == 0.0
    # day rollover resets (next UTC day) -> 0, not negative
    next_day = 1_700_000_000_000 + 86_400_000
    assert tracker.delta("NVDA", next_day, 10) == 0.0
    assert tracker.delta("NVDA", next_day + 60_000, 30) == 20.0


def test_yahoo_research_disabled_by_default_and_router_refuses(monkeypatch):
    monkeypatch.delenv("DATA_STREAMING_ALLOW_RESEARCH_SOURCES", raising=False)
    monkeypatch.delenv("MARKET_DATA_ALLOW_RESEARCH_STREAM", raising=False)
    monkeypatch.delenv("Data__Streaming__AllowResearchSources", raising=False)
    svc = StreamingService(registry=SubscriptionRegistry(), publisher=NullTickPublisher())
    assert svc.research_enabled is False
    assert svc.yahoo is None
    with pytest.raises(ValueError) as exc:
        svc.route_provider("AAPL", requested_provider="yahoo-research")
    assert "research_source_disabled" in str(exc.value)


def test_routing_crypto_never_to_finnhub_and_equity_never_to_binance(monkeypatch):
    monkeypatch.delenv("DATA_STREAMING_ALLOW_RESEARCH_SOURCES", raising=False)
    svc = StreamingService(registry=SubscriptionRegistry(), publisher=NullTickPublisher())
    assert svc.route_provider("BTC-USD") == "binance"
    assert svc.route_provider("AAPL") == "finnhub"
    with pytest.raises(ValueError):
        svc.route_provider("BTC-USD", requested_provider="finnhub")
    with pytest.raises(ValueError):
        svc.route_provider("AAPL", requested_provider="binance")
    with pytest.raises(ValueError):
        svc.route_provider("AAPL", requested_provider="nope")


@pytest.mark.asyncio
async def test_binance_ticks_flow_through_existing_candle_builder():
    factory = FakeSocketFactory(sessions=[[
        binance_trade("BTCUSDT", 100.0, 1.0, 1_700_000_000_000, 1),
        binance_trade("BTCUSDT", 101.0, 2.0, 1_700_000_010_000, 2),
        binance_trade("BTCUSDT", 99.0, 3.0, 1_700_000_020_000, 3),
        binance_trade("BTCUSDT", 102.0, 1.0, 1_700_000_060_000, 4),  # next bucket -> closes 1m
    ]])
    registry = SubscriptionRegistry()
    builder = CandleBuilder()
    events = []

    class HookPublisher:
        async def publish_tick(self, tick):
            events.extend(builder.ingest_tick(tick, "1m"))

        async def close(self):
            return None

    manager = BinanceStreamManager(publisher=HookPublisher(), registry=registry, websocket_factory=factory,
                                   min_backoff_seconds=0.01, max_backoff_seconds=0.02)
    await manager.subscribe(["BTC-USD"])
    await asyncio.sleep(0.1)
    await manager.stop()

    closes = [e for e in events if e.type == "candle_close"]
    assert len(closes) == 1
    bar = closes[0].candle
    assert bar.symbol == "BTC-USD"          # canonical
    assert bar.venue_symbol == "BTCUSDT"
    assert bar.quote_asset == "USDT"
    assert bar.open == 100.0 and bar.high == 101.0 and bar.low == 99.0 and bar.close == 99.0
    assert bar.volume == 6.0
    assert bar.source == "binance"
    assert bar.delayed_flag is False
    # channel/group naming uses canonical symbol
    close_event = closes[0]
    assert close_event.channel == "market:candle:BTC-USD:1m"

    # emitted tick payload carries canonical + venue + quote asset note
    # (checked via the manager->publisher path in test_binance_trade_payload_maps_to_normalized_tick_exact)

from app.candles.service import CandleAggregationService
from app.models import Candle, UpstreamUnavailable
from app.registry import ProviderRegistry


class FakeBinanceHistoryAdapter:
    name = "binance"
    source = "binance"
    research_only = False

    def __init__(self, candles=None, fail=False):
        self.candles = candles or []
        self.fail = fail
        self.calls = []

    def health(self):
        return {"configured": True, "ready": True, "status": "ok", "public": True}

    def get_history(self, symbol, interval, start, end):
        self.calls.append((symbol, interval, start, end))
        if self.fail:
            raise UpstreamUnavailable("binance_unavailable")
        return list(self.candles)

    def get_quote(self, symbol):
        raise UpstreamUnavailable("not_used")


@pytest.mark.asyncio
async def test_binance_gap_reconciles_via_klines_no_carried_close():
    # gap between 00:00 and 00:02; reconciliation returns enough 1m bars incl. 00:01
    base = 1_704_067_200_000  # 2024-01-01T00:00:00Z
    recon = []
    # provide 25 bars starting at 00:01 to satisfy quality gate; includes missing 00:01
    for i in range(1, 26):
        ts = base + i * 60_000
        from datetime import datetime, timezone
        t = datetime.fromtimestamp(ts/1000, tz=timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
        recon.append(Candle(t=t, o=100+i, h=101+i, l=99+i, c=100.5+i, v=10+i))
    adapter = FakeBinanceHistoryAdapter(candles=recon)
    reg = ProviderRegistry(providers={"binance": adapter}, quote_provider="finnhub", history_order=["binance"])
    svc = CandleAggregationService(reg)
    published = []
    async def fake_publish(event):
        published.append(event)
    svc.publisher.publish_candle_event = fake_publish  # type: ignore[method-assign]

    # first tick opens 00:00
    await svc.handle_tick(Tick(symbol="BTCUSDT", provider="binance", price=100.0, volume=1.0,
                               ts_utc_ms=base, source="binance", delayed_flag=False, trade_id="1"))
    # gap tick at 00:02 should close 00:00, detect gap, reconcile, but NOT fabricate carried close
    await svc.handle_tick(Tick(symbol="BTCUSDT", provider="binance", price=102.0, volume=1.0,
                               ts_utc_ms=base + 2*60_000, source="binance", delayed_flag=False, trade_id="2"))
    await asyncio.sleep(0.05)

    closes = [e for e in published if e.type == "candle_close"]
    # 00:00 real close exists
    assert any(c.candle.bucket_start_ms == base and c.candle.source == "binance" for c in closes)
    # gap reconciliation was attempted via klines (binance history)
    assert adapter.calls
    # no fabricated carried-close: reconciled bars come from klines, not copied from 00:00
    # (service may mark reconciled buckets internally; key guarantee is no synthetic/fabricated fill)
    # after reconciliation, 00:02 tick was not used to fabricate a 00:01 bar
    recon_bars = [c.candle for c in closes if c.candle.bucket_start_ms == base + 60_000]
    for b in recon_bars:
        assert b.close != 100.0  # would indicate carried close from 00:00


@pytest.mark.asyncio
async def test_binance_reconciliation_failure_marks_degraded_no_carried_close():
    adapter = FakeBinanceHistoryAdapter(fail=True)
    reg = ProviderRegistry(providers={"binance": adapter}, quote_provider="finnhub", history_order=["binance"])
    svc = CandleAggregationService(reg)
    published = []
    async def fake_publish(event):
        published.append(event)
    svc.publisher.publish_candle_event = fake_publish  # type: ignore[method-assign]

    await svc.handle_tick(Tick(symbol="BTCUSDT", provider="binance", price=100.0, volume=1.0,
                               ts_utc_ms=1_704_067_200_000, source="binance", delayed_flag=False, trade_id="1"))
    await svc.handle_tick(Tick(symbol="BTCUSDT", provider="binance", price=102.0, volume=1.0,
                               ts_utc_ms=1_704_067_320_000, source="binance", delayed_flag=False, trade_id="2"))  # gap
    await asyncio.sleep(0.05)

    # degraded/no carried close: no 00:01 fabricated candle, and 00:02 not opened
    closes = [e for e in published if e.type == "candle_close"]
    assert not any(c.candle.bucket_start_ms == 1_704_067_260_000 for c in closes)
    assert svc.builder.snapshot_open("BTCUSDT", "1m") is None


@pytest.mark.asyncio
async def test_binance_tick_uses_canonical_symbol_in_redis_channels():
    from app.streaming.redis_bus import symbol_channel

    tick = Tick.from_binance_trade({"s": "BTCUSDT", "p": "1.0", "q": "1.0", "T": 1_700_000_000_000, "t": 1})
    assert tick.symbol == "BTC-USD"
    assert symbol_channel(tick.symbol) == "market:tick:BTC-USD"
    d = tick.to_dict()
    assert d["symbol"] == "BTC-USD"
    assert d["venueSymbol"] == "BTCUSDT"
    assert d["quoteAsset"] == "USDT"
    assert "not USD" in d["quoteAssetNote"]
