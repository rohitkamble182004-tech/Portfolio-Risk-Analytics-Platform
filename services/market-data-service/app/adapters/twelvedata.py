"""TwelveData adapter: historical OHLCV (daily + intraday), env-only API key."""

from __future__ import annotations

from datetime import datetime

import httpx

from ..models import Candle, InvalidApiKey, Quote, RateLimited, UpstreamUnavailable
from ..normalization import (
    map_interval,
    normalize_symbol,
    normalize_timestamp,
    parse_interval,
)
from .base import classify_http_status, parse_json


class TwelveDataAdapter:
    name = "twelvedata"
    source = "twelvedata"
    research_only = False

    def __init__(
        self,
        api_key: str = "",
        base_url: str = "https://api.twelvedata.com",
        timeout: float = 15.0,
        transport: httpx.BaseTransport | None = None,
    ) -> None:
        self.api_key = (api_key or "").strip()
        self._client = httpx.Client(
            base_url=base_url.rstrip("/") + "/",
            timeout=timeout,
            transport=transport,
        )

    def health(self) -> dict[str, object]:
        return {
            "configured": bool(self.api_key),
            "ready": bool(self.api_key),
            "status": "ok" if self.api_key else "missing_api_key",
        }

    def _require_key(self) -> str:
        if not self.api_key:
            raise InvalidApiKey("twelvedata_missing_api_key")
        return self.api_key

    @staticmethod
    def _check_error(payload: dict[str, object]) -> None:
        if payload.get("status") != "error":
            return
        message = str(payload.get("message") or "unknown_error").lower()
        if "credit" in message or "limit" in message or "quota" in message:
            raise RateLimited("twelvedata_rate_limited")
        if "api key" in message or "unauthorized" in message:
            raise InvalidApiKey("twelvedata_invalid_api_key")
        raise UpstreamUnavailable(f"twelvedata_error:{message[:80]}")

    @staticmethod
    def _date_param(value: str, interval: str) -> str:
        iso = normalize_timestamp(value)
        return iso if interval not in ("1d", "1w") else iso[:10]

    def get_history(self, raw_symbol: str, interval: str, start: str, end: str) -> list[Candle]:
        symbol = normalize_symbol(raw_symbol)
        canon = parse_interval(interval, self.name)
        api_key = self._require_key()
        response = self._client.get(
            "time_series",
            params={
                "symbol": symbol,
                "interval": map_interval(self.name, canon),
                "start_date": self._date_param(start, canon),
                "end_date": self._date_param(end, canon),
                "apikey": api_key,
                "format": "JSON",
                "outputsize": 5000,
            },
        )
        classify_http_status(response, self.name, premium_on_403=False)
        payload = parse_json(response, self.name)
        self._check_error(payload)
        values = payload.get("values")
        if not isinstance(values, list):
            raise UpstreamUnavailable("invalid_payload")
        candles: list[Candle] = []
        for row in values:
            if not isinstance(row, dict):
                continue
            try:
                candle = Candle(
                    t=normalize_timestamp(str(row["datetime"])),
                    o=float(row["open"]),
                    h=float(row["high"]),
                    l=float(row["low"]),
                    c=float(row["close"]),
                    v=float(row.get("volume") or 0),
                )
            except (KeyError, TypeError, ValueError, UpstreamUnavailable):
                continue
            if candle.c > 0:
                candles.append(candle)
        candles.sort(key=lambda bar: bar.t)
        return candles

    def get_quote(self, raw_symbol: str) -> Quote:
        symbol = normalize_symbol(raw_symbol)
        api_key = self._require_key()
        response = self._client.get(
            "quote",
            params={"symbol": symbol, "apikey": api_key},
        )
        classify_http_status(response, self.name, premium_on_403=False)
        payload = parse_json(response, self.name)
        self._check_error(payload)
        raw_price = payload.get("close") if payload.get("close") is not None else payload.get("price")
        try:
            price = float(raw_price)  # type: ignore[arg-type]
        except (TypeError, ValueError) as exc:
            raise UpstreamUnavailable("no_quote_data") from exc
        if price <= 0:
            raise UpstreamUnavailable("no_quote_data")
        as_of = None
        if payload.get("datetime"):
            try:
                as_of = normalize_timestamp(str(payload["datetime"]))
            except UpstreamUnavailable:
                as_of = None
        return Quote(
            symbol=symbol,
            price=price,
            currency=str(payload.get("currency") or "USD"),
            as_of_utc=as_of,
            status="ok",
            source=self.source,
            delayed=True,
            reason=None,
        )
