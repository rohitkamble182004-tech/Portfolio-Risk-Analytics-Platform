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
    trade_id: str | None = None
    venue_symbol: str | None = None
    quote_asset: str | None = None

    def to_dict(self) -> dict[str, Any]:
        d = {
            "symbol": self.symbol,
            "provider": self.provider,
            "price": self.price,
            "volume": self.volume,
            "ts_utc_ms": self.ts_utc_ms,
            "source": self.source,
            "delayed_flag": self.delayed_flag,
        }
        if self.trade_id is not None:
            d["trade_id"] = self.trade_id
        if self.venue_symbol is not None:
            d["venueSymbol"] = self.venue_symbol
        if self.quote_asset is not None:
            d["quoteAsset"] = self.quote_asset
            d["quoteAssetNote"] = "USDT is a stablecoin quote asset, not USD" if self.quote_asset == "USDT" else None
            if d["quoteAssetNote"] is None:
                del d["quoteAssetNote"]
        return d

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

    @staticmethod
    def from_binance_trade(trade: dict[str, Any], *, delayed_flag: bool = False) -> "Tick":
        """Normalize a Binance trade payload into the canonical Tick.

        Binance public trade stream is real-time market data (delayed_flag False).
        Expected fields: s (symbol), p (price), q (qty), T (trade time ms), t (trade id).
        USDT quote != USD; canonical symbol is user-facing (e.g. BTC-USD) while
        venueSymbol preserves the Binance pair (BTCUSDT).
        """
        from .binance_symbols import canonical_crypto_symbol, quote_asset, venue_symbol

        raw_symbol = str(trade.get("s", ""))
        canonical = canonical_crypto_symbol(raw_symbol)
        symbol = normalize_symbol(canonical)
        price = float(trade["p"])
        if price <= 0:
            raise ValueError("non_positive_price")
        volume = float(trade.get("q") or 0)
        ts_ms = int(trade.get("T") or trade.get("E") or 0)
        if ts_ms <= 0:
            raise ValueError("missing_timestamp")
        trade_raw = trade.get("t")
        trade_id = str(trade_raw) if trade_raw is not None else None
        venue = venue_symbol(canonical)
        return Tick(
            symbol=symbol,
            provider="binance",
            price=price,
            volume=volume,
            ts_utc_ms=ts_ms,
            source="binance",
            delayed_flag=bool(delayed_flag),
            trade_id=trade_id,
            venue_symbol=venue,
            quote_asset=quote_asset(canonical),
        )

    @staticmethod
    def from_yahoo_trade(message: dict[str, Any], *, volume_delta: float, delayed_flag: bool = True) -> "Tick":
        """Normalize a yfinance AsyncWebSocket message into canonical Tick.

        Research-only source. yfinance day_volume is cumulative; caller passes delta.
        """
        symbol = normalize_symbol(str(message.get("id", "")))
        price = float(message["price"])
        if price <= 0:
            raise ValueError("non_positive_price")
        ts_ms = int(message.get("time") or 0)
        if ts_ms <= 0:
            raise ValueError("missing_timestamp")
        # Guard seconds-vs-ms
        if ts_ms < 10_000_000_000:
            ts_ms *= 1000
        return Tick(
            symbol=symbol,
            provider="yahoo-research",
            price=price,
            volume=max(float(volume_delta), 0.0),
            ts_utc_ms=ts_ms,
            source="yahoo-research",
            delayed_flag=bool(delayed_flag),
        )
