"""Binance public market-data adapter (klines history, no API key).

Used for crypto historical backfill and gap reconciliation. Public endpoints only.
Honesty: no keys, no fabricated data. USDT quote asset is NOT USD (symbol note).
"""
from __future__ import annotations

from datetime import datetime, timezone

import httpx

from ..models import Candle, Quote, RateLimited, UpstreamUnavailable
from ..normalization import map_interval, normalize_symbol, normalize_timestamp, parse_interval
from ..streaming.binance_symbols import canonical_crypto_symbol, is_crypto_symbol, to_binance_stream_symbol
from .base import classify_http_status


class BinanceAdapter:
    name = "binance"
    source = "binance"
    research_only = False

    def __init__(
        self,
        base_url: str = "https://api.binance.com",
        timeout: float = 15.0,
        transport: httpx.BaseTransport | None = None,
    ) -> None:
        self._client = httpx.Client(base_url=base_url.rstrip("/") + "/", timeout=timeout, transport=transport)

    def health(self) -> dict[str, object]:
        return {
            "configured": True,
            "ready": True,
            "status": "ok",
            "public": True,
            "apiKeyRequired": False,
            "note": "Public market-data endpoints; observe Binance IP rate limits and regional availability.",
        }

    def _normalize_crypto(self, raw_symbol: str) -> tuple[str, str]:
        symbol = canonical_crypto_symbol(raw_symbol)
        symbol = normalize_symbol(symbol)
        if not is_crypto_symbol(symbol):
            raise UpstreamUnavailable(f"unsupported_binance_symbol:{symbol}")
        pair = to_binance_stream_symbol(symbol).upper()
        return symbol, pair

    def get_quote(self, raw_symbol: str) -> Quote:
        # Quote endpoint exists, but keep simple/explicit. Used rarely; streaming is primary.
        symbol, pair = self._normalize_crypto(raw_symbol)
        response = self._client.get("api/v3/ticker/price", params={"symbol": pair})
        self._classify(response)
        try:
            payload = response.json()
        except Exception as exc:
            raise UpstreamUnavailable("binance_invalid_payload") from exc
        if not isinstance(payload, dict):
            raise UpstreamUnavailable("binance_invalid_payload")
        try:
            price = float(payload["price"])
        except Exception as exc:
            raise UpstreamUnavailable("no_quote_data") from exc
        if price <= 0:
            raise UpstreamUnavailable("no_quote_data")
        return Quote(
            symbol=symbol,
            price=price,
            currency="USDT",  # honesty: Binance crypto quotes are in USDT, not USD
            as_of_utc=datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
            status="ok",
            source=self.source,
            delayed=False,
            reason=None,
        )

    def get_history(self, raw_symbol: str, interval: str, start: str, end: str) -> list[Candle]:
        symbol, pair = self._normalize_crypto(raw_symbol)
        canon = parse_interval(interval, self.name)
        binance_interval = map_interval(self.name, canon)
        start_ms = int(datetime.fromisoformat(normalize_timestamp(start).replace("Z", "+00:00")).timestamp() * 1000)
        end_ms = int(datetime.fromisoformat(normalize_timestamp(end).replace("Z", "+00:00")).timestamp() * 1000)
        candles: list[Candle] = []
        cursor = start_ms
        # paginate (klines max limit 1000)
        for _ in range(20):
            params = {
                "symbol": pair,
                "interval": binance_interval,
                "startTime": cursor,
                "endTime": end_ms,
                "limit": 1000,
            }
            response = self._client.get("api/v3/klines", params=params)
            self._classify(response)
            try:
                payload = response.json()
            except Exception as exc:
                raise UpstreamUnavailable("binance_invalid_payload") from exc
            if not isinstance(payload, list) or not payload:
                break
            last_open = None
            for row in payload:
                if not isinstance(row, list) or len(row) < 6:
                    continue
                try:
                    open_time = int(row[0])
                    c = Candle(
                        t=normalize_timestamp(open_time / 1000),
                        o=float(row[1]),
                        h=float(row[2]),
                        l=float(row[3]),
                        c=float(row[4]),
                        v=float(row[5]),
                    )
                except Exception:
                    continue
                if c.c > 0:
                    candles.append(c)
                    last_open = open_time
            if last_open is None or len(payload) < 1000:
                break
            cursor = last_open + 1
            if cursor >= end_ms:
                break
        candles.sort(key=lambda bar: bar.t)
        # dedupe by timestamp
        deduped: list[Candle] = []
        seen: set[str] = set()
        for c in candles:
            if c.t in seen:
                continue
            seen.add(c.t)
            deduped.append(c)
        return deduped

    def _classify(self, response: httpx.Response) -> None:
        status = response.status_code
        if status == 418 or status == 429:
            raise RateLimited("binance_rate_limited")
        if status == 451:
            raise UpstreamUnavailable("binance_region_restricted")
        if status == 403:
            raise UpstreamUnavailable("binance_forbidden")
        if not response.is_success:
            raise UpstreamUnavailable(f"binance_http_{status}")
