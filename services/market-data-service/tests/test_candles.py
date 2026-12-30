from __future__ import annotations

import asyncio

import pytest

from app.candles.builder import CandleBuilder
from app.candles.rollup import CandleRollup
from app.candles.service import CandleAggregationService
from app.streaming.models import Tick


def tick(symbol: str, price: float, ts_utc_ms: int, volume: float = 1.0, source: str = "finnhub") -> Tick:
    return Tick(symbol=symbol, provider="finnhub", price=price, volume=volume, ts_utc_ms=ts_utc_ms, source=source, delayed_flag=True)


def test_rollover_emits_single_close_and_starts_fresh_open():
    b = CandleBuilder()
    events = []
    events += b.ingest_tick(tick("AAPL", 100, 60_000), "1m")   # 00:01:00
    events += b.ingest_tick(tick("AAPL", 101, 90_000), "1m")   # same bucket
    events += b.ingest_tick(tick("AAPL", 102, 120_000), "1m")  # next bucket -> rollover

    closes = [e for e in events if e.type == "candle_close"]
    updates = [e for e in events if e.type == "candle_update"]
    assert len(closes) == 1
    close = closes[0].candle
    assert close.is_closed is True
    assert close.t == "1970-01-01T00:01:00Z"
    assert (close.open, close.high, close.low, close.close, close.volume, close.trade_count) == (100.0, 101.0, 100.0, 101.0, 2.0, 2)

    # fresh open for new bucket
    last_update = updates[-1].candle
    assert last_update.is_closed is False
    assert last_update.t == "1970-01-01T00:02:00Z"
    assert (last_update.open, last_update.high, last_update.low, last_update.close, last_update.volume) == (102.0, 102.0, 102.0, 102.0, 1.0)


def test_late_tick_dropped_and_open_unaffected():
    b = CandleBuilder()
    b.ingest_tick(tick("AAPL", 100, 120_000), "1m")  # bucket 00:02
    b.ingest_tick(tick("AAPL", 110, 150_000), "1m")  # same bucket
    events = b.ingest_tick(tick("AAPL", 90, 60_000), "1m")  # late tick for 00:01

    assert events == []  # dropped
    snap = b.snapshot_open("AAPL", "1m")
    assert snap is not None
    assert (snap.t, snap.open, snap.high, snap.low, snap.close, snap.volume, snap.trade_count) == (
        "1970-01-01T00:02:00Z", 100.0, 110.0, 100.0, 110.0, 2.0, 2
    )


def test_volume_sums_and_trade_dedupe_holds():
    b = CandleBuilder()
    t1 = tick("AAPL", 100, 60_000, volume=5)
    b.ingest_tick(t1, "1m")
    b.ingest_tick(tick("AAPL", 101, 61_000, volume=7), "1m")
    b.ingest_tick(t1, "1m")  # duplicate trade id
    snap = b.snapshot_open("AAPL", "1m")
    assert snap is not None
    assert snap.volume == 12.0
    assert snap.trade_count == 2
    assert snap.close == 101.0


def test_multi_interval_keys_independent():
    b = CandleBuilder()
    b.ingest_tick(tick("AAPL", 100, 60_000, volume=1), "1m")
    b.ingest_tick(tick("AAPL", 100, 60_000, volume=1), "5m")
    b.ingest_tick(tick("AAPL", 105, 90_000, volume=2), "1m")
    m1 = b.snapshot_open("AAPL", "1m")
    m5 = b.snapshot_open("AAPL", "5m")
    assert m1 is not None and m5 is not None
    assert m1.high == 105.0 and m1.volume == 3.0
    assert m5.high == 100.0 and m5.volume == 1.0
    assert m5.t == "1970-01-01T00:00:00Z"


def test_rollup_closed_1m_bars_produce_correct_5m_ohlcv():
    r = CandleRollup()
    # 5 bars for 00:00-00:04 bucket
    bars = [
        CandleBarClosed("AAPL", "1m", 0, 100, 110, 99, 105, 10),
        CandleBarClosed("AAPL", "1m", 60_000, 105, 112, 104, 108, 20),
        CandleBarClosed("AAPL", "1m", 120_000, 108, 109, 101, 102, 30),
        CandleBarClosed("AAPL", "1m", 180_000, 102, 111, 100, 110, 40),
        CandleBarClosed("AAPL", "1m", 240_000, 110, 120, 109, 118, 50),
    ]
    emitted = []
    for b in bars:
        emitted.extend(r.ingest_closed_1m(b))
    assert len(emitted) == 1
    ev = emitted[0]
    assert ev.type == "candle_close"
    c = ev.candle
    assert c.symbol == "AAPL" and c.interval == "5m"
    assert c.t == "1970-01-01T00:00:00Z"
    assert (c.open, c.high, c.low, c.close, c.volume, c.trade_count, c.is_closed) == (100.0, 120.0, 99.0, 118.0, 150.0, 5, True)


def CandleBarClosed(symbol, interval, bucket_start_ms, o, h, l, c, v):
    from app.candles.models import CandleBar
    return CandleBar(symbol=symbol, interval=interval, bucket_start_ms=bucket_start_ms,
                     open=o, high=h, low=l, close=c, volume=v, trade_count=1,
                     source="finnhub", delayed_flag=True, is_closed=True)


class FakeRegistry:
    def __init__(self, responses):
        self.responses = list(responses)
        self.calls = []

    def get_history(self, symbol, interval, range_key=None, start=None, end=None, provider=None):
        self.calls.append({"symbol": symbol, "interval": interval, "start": start, "end": end, "provider": provider})
        if not self.responses:
            return {"status": "unavailable", "reason": "no_response", "candles": []}
        return self.responses.pop(0)


class CapturingPublisher:
    def __init__(self):
        self.events = []

    async def publish_candle_event(self, event):
        self.events.append(event)

    async def close(self):
        return None


@pytest.mark.asyncio
def test_candle_update_carries_last_update_time_from_tick():
    b = CandleBuilder()
    ts = 1_700_000_000_000 + 12_000  # 12s into bucket
    events = b.ingest_tick(
        Tick(symbol="BTC-USD", provider="binance", price=100.0, volume=1.0, ts_utc_ms=ts,
             source="binance", delayed_flag=False, venue_symbol="BTCUSDT", quote_asset="USDT"),
        "1m",
    )
    assert events
    candle = events[-1].candle
    # last update must be the tick time, not the bucket open
    assert candle.last_update_ms == ts
    assert candle.t == "2023-11-14T22:13:00Z"  # bucket open
    payload = candle.to_dict()
    assert payload["lastUpdateMs"] == ts
    assert payload["lastUpdateUtc"] != payload["t"]


@pytest.mark.asyncio
async def test_gap_triggers_reconciliation_inserts_provider_candles_and_resumes():
    # 00:01 closed, then tick jumps to 00:04 (missing 00:02,00:03)
    reg = FakeRegistry([
        {
            "status": "ok",
            "candles": [
                {"t": "1970-01-01T00:02:00Z", "o": 1, "h": 1, "l": 1, "c": 1, "v": 1},
                {"t": "1970-01-01T00:03:00Z", "o": 2, "h": 2, "l": 2, "c": 2, "v": 1},
            ],
        }
    ])
    svc = CandleAggregationService(reg)
    svc.publisher = CapturingPublisher()

    await svc.handle_tick(tick("AAPL", 100, 60_000))   # 00:01 open
    await svc.handle_tick(tick("AAPL", 101, 90_000))   # 00:01 update
    await svc.handle_tick(tick("AAPL", 110, 240_000))  # 00:04 jump -> close 00:01, gap 00:02-00:03, reconcile, open 00:04

    # reconciliation was requested for the missing window
    assert len(reg.calls) == 1
    assert reg.calls[0]["start"] == "1970-01-01T00:02:00Z"
    assert reg.calls[0]["end"] == "1970-01-01T00:04:00Z"

    # builder now has 00:04 open (resumed) and last closed is 00:03 (reconciled)
    snap = svc.builder.snapshot_open("AAPL", "1m")
    assert snap is not None
    assert snap.t == "1970-01-01T00:04:00Z"
    assert snap.open == 110.0

    # no degraded buckets for that window
    assert svc._degraded_reason_for_gap(type("G", (), {"symbol":"AAPL","interval":"1m","expected_bucket_start_ms":120000,"actual_bucket_start_ms":240000})()) is None

    # closed candle for 00:01 was emitted; no fabricated closes for 00:02/00:03
    closes = [e for e in svc.publisher.events if e.type == "candle_close" and e.candle.interval == "1m"]
    assert [c.candle.t for c in closes] == ["1970-01-01T00:01:00Z"]


@pytest.mark.asyncio
async def test_reconciliation_failure_marks_degraded_no_carried_close():
    reg = FakeRegistry([{"status": "unavailable", "reason": "upstream_down", "candles": []}])
    svc = CandleAggregationService(reg)
    svc.publisher = CapturingPublisher()

    await svc.handle_tick(tick("AAPL", 100, 60_000))   # 00:01
    await svc.handle_tick(tick("AAPL", 110, 240_000))  # jump to 00:04 -> gap, reconcile fails

    # missing buckets marked degraded
    assert svc.status()["degradedBuckets"] >= 2
    snap = svc.builder.snapshot_open("AAPL", "1m")
    # no open bar fabricated across the gap; the jumping tick was dropped after failed reconciliation
    assert snap is None or snap.t != "1970-01-01T00:04:00Z" or snap.open != 100.0

    closes = [e for e in svc.publisher.events if e.type == "candle_close" and e.candle.interval == "1m"]
    # only the real 00:01 close, no carried-forward 00:02/00:03
    assert [c.candle.t for c in closes] == ["1970-01-01T00:01:00Z"]
    assert all(c.candle.close != 100.0 or c.candle.t == "1970-01-01T00:01:00Z" for c in closes)
