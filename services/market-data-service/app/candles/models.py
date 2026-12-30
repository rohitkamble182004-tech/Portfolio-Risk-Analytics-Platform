from __future__ import annotations

from dataclasses import dataclass
from typing import Any, Literal

CandleEventType = Literal["candle_update", "candle_close"]
INTERVAL_MS: dict[str, int] = {
    "1m": 60_000,
    "5m": 5 * 60_000,
    "15m": 15 * 60_000,
    "30m": 30 * 60_000,
    "1h": 60 * 60_000,
    "4h": 4 * 60 * 60_000,
    "1d": 24 * 60 * 60_000,
    "1w": 7 * 24 * 60 * 60_000,
}
CANONICAL_INTERVALS = tuple(INTERVAL_MS.keys())
ROLLUP_SOURCES: dict[str, str] = {"5m": "1m", "15m": "1m", "30m": "1m", "1h": "1m"}


def bucket_start_ms(ts_utc_ms: int, interval: str) -> int:
    ms = INTERVAL_MS[interval]
    return (int(ts_utc_ms) // ms) * ms


def bucket_end_ms(bucket_start: int, interval: str) -> int:
    return int(bucket_start) + INTERVAL_MS[interval]


def iso_from_ms(ts_utc_ms: int) -> str:
    # UTC ISO-8601 Z
    from datetime import datetime, timezone

    return datetime.fromtimestamp(ts_utc_ms / 1000, tz=timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


@dataclass(frozen=True)
class CandleBar:
    symbol: str
    interval: str
    bucket_start_ms: int
    open: float
    high: float
    low: float
    close: float
    volume: float
    trade_count: int
    source: str
    delayed_flag: bool
    is_closed: bool
    venue_symbol: str | None = None
    quote_asset: str | None = None
    last_update_ms: int | None = None

    @property
    def t(self) -> str:
        return iso_from_ms(self.bucket_start_ms)

    def to_dict(self) -> dict[str, Any]:
        d = {
            "symbol": self.symbol,
            "interval": self.interval,
            "t": self.t,
            "bucketStartMs": self.bucket_start_ms,
            "o": self.open,
            "h": self.high,
            "l": self.low,
            "c": self.close,
            "v": self.volume,
            "tradeCount": self.trade_count,
            "source": self.source,
            "delayedFlag": self.delayed_flag,
            "isClosed": self.is_closed,
        }
        if self.venue_symbol is not None:
            d["venueSymbol"] = self.venue_symbol
        if self.quote_asset is not None:
            d["quoteAsset"] = self.quote_asset
            d["quoteAssetNote"] = "USDT is a stablecoin quote asset, not USD" if self.quote_asset == "USDT" else None
            if d["quoteAssetNote"] is None:
                del d["quoteAssetNote"]
        if self.last_update_ms is not None:
            d["lastUpdateMs"] = self.last_update_ms
            d["lastUpdateUtc"] = iso_from_ms(self.last_update_ms)
        return d


@dataclass(frozen=True)
class CandleEvent:
    type: CandleEventType
    candle: CandleBar

    @property
    def channel(self) -> str:
        if self.type == "candle_close":
            return f"market:candle:{self.candle.symbol}:{self.candle.interval}"
        return f"market:candle:live:{self.candle.symbol}:{self.candle.interval}"

    def to_dict(self) -> dict[str, Any]:
        return {"type": self.type, "channel": self.channel, "candle": self.candle.to_dict()}
