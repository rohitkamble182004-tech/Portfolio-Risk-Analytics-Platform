"""Finnhub adapter: verified free-tier quotes/search; candles require a paid plan."""

from __future__ import annotations

from datetime import datetime, timezone

import httpx

from ..models import Candle, InvalidApiKey, PremiumRequired, Quote, UpstreamUnavailable
from ..normalization import (
    map_interval,
    normalize_symbol,
    normalize_timestamp,
    parse_interval,
)
from .base import classify_http_status, parse_json


class FinnhubAdapter:
    name = "finnhub"
    source = "finnhub"
    research_only = False

    def __init__(
        self,
        api_key: str = "",
        base_url: str = "https://finnhub.io/api/v1",
        candles_enabled: bool = False,
        timeout: float = 15.0,
        transport: httpx.BaseTransport | None = None,
    ) -> None:
        self.api_key = (api_key or "").strip()
        self.candles_enabled = candles_enabled
        self._client = httpx.Client(
            base_url=base_url.rstrip("/") + "/",
            timeout=timeout,
            transport=transport,
        )

    def health(self) -> dict[str, object]:
        if not self.api_key:
            return {"configured": False, "ready": False, "status": "missing_api_key"}
        return {
            "configured": True,
            "ready": True,
            "status": "ok",
            "candlesEnabled": self.candles_enabled,
        }

    def _require_key(self) -> str:
        if not self.api_key:
            raise InvalidApiKey("finnhub_missing_api_key")
        return self.api_key

    def get_quote(self, raw_symbol: str) -> Quote:
        symbol = normalize_symbol(raw_symbol)
        token = self._require_key()
        response = self._client.get("quote", params={"symbol": symbol, "token": token})
        classify_http_status(response, self.name, premium_on_403=False)
        payload = parse_json(response, self.name)
        price = payload.get("c")
        if not isinstance(price, (int, float)) or isinstance(price, bool) or price <= 0:
            raise UpstreamUnavailable("no_quote_data")
        ts = payload.get("t")
        as_of = normalize_timestamp(int(ts)) if isinstance(ts, (int, float)) and ts > 0 else None
        currency = payload.get("currency") if isinstance(payload.get("currency"), str) else "USD"
        return Quote(
            symbol=symbol,
            price=float(price),
            currency=currency,
            as_of_utc=as_of,
            status="ok",
            source=self.source,
            delayed=True,  # Finnhub free-tier quotes are delayed/historical, never labeled live.
            reason=None,
        )

    def get_history(self, raw_symbol: str, interval: str, start: str, end: str) -> list[Candle]:
        symbol = normalize_symbol(raw_symbol)
        canon = parse_interval(interval, self.name)
        token = self._require_key()
        if not self.candles_enabled:
            raise PremiumRequired("finnhub_candles_premium_required")
        start_dt = datetime.fromisoformat(normalize_timestamp(start).replace("Z", "+00:00"))
        end_dt = datetime.fromisoformat(normalize_timestamp(end).replace("Z", "+00:00"))
        from_unix = int(start_dt.astimezone(timezone.utc).timestamp())
        to_unix = int(end_dt.astimezone(timezone.utc).timestamp())
        response = self._client.get(
            "stock/candle",
            params={
                "symbol": symbol,
                "resolution": map_interval(self.name, canon),
                "from": from_unix,
                "to": to_unix,
                "token": token,
            },
        )
        classify_http_status(response, self.name, premium_on_403=True)
        payload = parse_json(response, self.name)
        if payload.get("s") == "no_data":
            raise UpstreamUnavailable("no_data")
        arrays = {key: payload.get(key) for key in ("t", "o", "h", "l", "c", "v")}
        if not all(isinstance(value, list) for value in arrays.values()):
            raise UpstreamUnavailable("invalid_payload")
        length = min(len(arrays[key]) for key in arrays)  # type: ignore[arg-type]
        candles = [
            Candle(
                t=normalize_timestamp(arrays["t"][i]),  # type: ignore[index]
                o=float(arrays["o"][i]),  # type: ignore[index]
                h=float(arrays["h"][i]),  # type: ignore[index]
                l=float(arrays["l"][i]),  # type: ignore[index]
                c=float(arrays["c"][i]),  # type: ignore[index]
                v=float(arrays["v"][i]),  # type: ignore[index]
            )
            for i in range(length)
            if float(arrays["c"][i]) > 0  # type: ignore[index]
        ]
        candles.sort(key=lambda bar: bar.t)
        return candles

    def search(self, query: str) -> list[dict[str, object]]:
        q = (query or "").strip()
        if len(q) < 1 or len(q) > 64:
            return []
        token = self._require_key()
        response = self._client.get("search", params={"q": q, "token": token})
        classify_http_status(response, self.name, premium_on_403=False)
        payload = parse_json(response, self.name)
        results = payload.get("result")
        if not isinstance(results, list):
            raise UpstreamUnavailable("invalid_payload")
        out: list[dict[str, object]] = []
        for row in results:
            if not isinstance(row, dict):
                continue
            symbol = str(row.get("symbol") or "").strip().upper()
            if not symbol or len(out) >= 20:
                continue
            try:
                symbol = normalize_symbol(symbol)
            except UpstreamUnavailable:
                continue
            out.append(
                {
                    "symbol": symbol,
                    "description": str(row.get("description") or ""),
                    "type": str(row.get("type") or ""),
                    "currency": str(row.get("currency") or "USD"),
                }
            )
        return out
