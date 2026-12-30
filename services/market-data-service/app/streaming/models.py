"""Normalized streaming tick contract.

Every tick carries source + delayed_flag; never label delayed data live.
"""
from __future__ import annotations

from dataclasses import dataclass
from typing import Any

from ..normalization import normalize_symbol, normalize_timestamp


@dataclass(frozen=True)
class Tick:
    symbol: str
    provider: str
    price: float
    volume: float | None
    ts_utc_ms: int
    source: str
    delayed_flag: bool

    def to_dict(self) -> dict[str, Any]:
        return {
            "symbol": self.symbol,
            "provider": self.provider,
            "price": self.price,
            "volume": self.volume,
            "ts_utc_ms": self.ts_utc_ms,
            "source": self.source,
            "delayed_flag": self.delayed_flag,
        }

    @staticmethod
    def from_finnhub_trade(trade: dict[str, Any], *, delayed_flag: bool = True) -> "Tick":
        """Normalize a Finnhub trade message {s,p,t,v,...} into the canonical Tick.

        Finnhub free-tier WS is delayed; delayed_flag defaults to True and must never
        be flipped to "live" without an explicit verified-live provider contract.
        """
        symbol = normalize_symbol(str(trade.get("s", "")))
        price = float(trade["p"])
        if price <= 0:
            raise ValueError("non_positive_price")
        ts_ms = int(trade["t"])
        if ts_ms <= 0:
            # fall back to normalized timestamp parsing for non-ms inputs
            ts_iso = normalize_timestamp(trade["t"])
            # normalize_timestamp returns ISO string; convert to ms
            from datetime import datetime, timezone
            dt = datetime.fromisoformat(ts_iso.replace("Z", "+00:00")).astimezone(timezone.utc)
            ts_ms = int(dt.timestamp() * 1000)
        volume_raw = trade.get("v")
        volume = float(volume_raw) if volume_raw is not None else None
        return Tick(
            symbol=symbol,
            provider="finnhub",
            price=price,
            volume=volume,
            ts_utc_ms=ts_ms,
            source="finnhub",
            delayed_flag=bool(delayed_flag),
        )
