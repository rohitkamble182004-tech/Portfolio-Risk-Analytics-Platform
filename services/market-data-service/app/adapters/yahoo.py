"""Yahoo research/backfill adapter — research-only, never a live quote source.

WARNING: yfinance is an unofficial interface. Do not use for paid redistribution
without confirming Yahoo's terms. All output is tagged source="yahoo-research"
and delayed=True; no live StreamingProvider is implemented here (Phase 2).
"""

from __future__ import annotations

from collections.abc import Callable
from typing import Any

from ..models import Candle, Quote, UpstreamUnavailable
from ..normalization import map_interval, normalize_symbol, normalize_timestamp, parse_interval


def _default_downloader(symbol: str, interval: str, start: str, end: str) -> Any:
    try:
        import yfinance as yf
    except ImportError as exc:
        raise UpstreamUnavailable("yfinance_not_installed") from exc
    return yf.download(
        symbol,
        interval=interval,
        start=start[:10],
        end=end[:10],
        auto_adjust=False,
        progress=False,
        threads=False,
    )


class YahooResearchAdapter:
    name = "yahoo-research"
    source = "yahoo-research"
    research_only = True

    def __init__(self, downloader: Callable[[str, str, str, str], Any] | None = None) -> None:
        self._downloader = downloader or _default_downloader

    def health(self) -> dict[str, object]:
        return {
            "configured": True,
            "ready": True,
            "status": "research_only",
            "researchOnly": True,
        }

    def get_quote(self, raw_symbol: str) -> Quote:
        symbol = normalize_symbol(raw_symbol)
        return Quote(
            symbol=symbol,
            price=None,
            currency="USD",
            as_of_utc=None,
            status="unavailable",
            source=self.source,
            delayed=True,
            reason="research_only_no_quote",
        )

    def get_history(self, raw_symbol: str, interval: str, start: str, end: str) -> list[Candle]:
        symbol = normalize_symbol(raw_symbol)
        canon = parse_interval(interval, self.name)
        yf_interval = map_interval(self.name, canon)
        try:
            frame = self._downloader(symbol, yf_interval, normalize_timestamp(start), normalize_timestamp(end))
        except UpstreamUnavailable:
            raise
        except Exception as exc:
            raise UpstreamUnavailable("yahoo_research_fetch_failed") from exc
        if frame is None or getattr(frame, "empty", True):
            raise UpstreamUnavailable("no_data")

        columns = getattr(frame, "columns", None)
        if columns is not None and hasattr(columns, "get_level_values"):
            # yfinance may return MultiIndex columns such as ("Close", "AAPL").
            frame = frame.copy()
            frame.columns = columns.get_level_values(0)

        candles: list[Candle] = []
        for timestamp, row in frame.iterrows():
            try:
                candle = Candle(
                    t=normalize_timestamp(timestamp),
                    o=float(row["Open"]),
                    h=float(row["High"]),
                    l=float(row["Low"]),
                    c=float(row["Close"]),
                    v=float(row.get("Volume") or 0),  # type: ignore[union-attr]
                )
            except (KeyError, TypeError, ValueError, UpstreamUnavailable):
                continue
            if candle.c > 0:
                candles.append(candle)
        candles.sort(key=lambda bar: bar.t)
        return candles
