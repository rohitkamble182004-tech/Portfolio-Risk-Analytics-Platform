"""Symbol, timestamp, interval and window normalization (UTC everywhere)."""

from __future__ import annotations

import re
from datetime import datetime, timedelta, timezone

from .models import UpstreamUnavailable

CANONICAL_INTERVALS: tuple[str, ...] = ("1m", "5m", "15m", "30m", "1h", "4h", "1d", "1w")

INTERVAL_MAP: dict[str, dict[str, str]] = {
    "finnhub": {
        "1m": "1",
        "5m": "5",
        "15m": "15",
        "30m": "30",
        "1h": "60",
        "1d": "D",
        "1w": "W",
    },
    "twelvedata": {
        "1m": "1min",
        "5m": "5min",
        "15m": "15min",
        "30m": "30min",
        "1h": "1h",
        "4h": "4h",
        "1d": "1day",
        "1w": "1week",
    },
    "yahoo-research": {
        "1m": "1m",
        "5m": "5m",
        "15m": "15m",
        "30m": "30m",
        "1h": "60m",
        "1d": "1d",
        "1w": "1wk",
    },
    "binance": {
        "1m": "1m",
        "5m": "5m",
        "15m": "15m",
        "30m": "30m",
        "1h": "1h",
        "4h": "4h",
        "1d": "1d",
        "1w": "1w",
    },
}

RANGE_DURATIONS: dict[str, timedelta] = {
    "1d": timedelta(days=1),
    "1w": timedelta(weeks=1),
    "1m": timedelta(days=30),
    "1mo": timedelta(days=30),
    "3m": timedelta(days=90),
    "3mo": timedelta(days=90),
    "6m": timedelta(days=180),
    "6mo": timedelta(days=180),
    "1y": timedelta(days=365),
    "5y": timedelta(days=365 * 5),
}

_SYMBOL_RE = re.compile(r"^[A-Z0-9][A-Z0-9._-]{0,31}$")


def normalize_symbol(raw: str) -> str:
    """Uppercase/trim and reject unsafe or empty symbols (no URL injection)."""
    symbol = (raw or "").strip().upper()
    if not _SYMBOL_RE.fullmatch(symbol):
        raise UpstreamUnavailable(f"invalid_symbol:{raw!r}")
    return symbol


def normalize_timestamp(value: object) -> str:
    """Normalize unix seconds, ISO strings, date strings or datetimes to UTC ISO-8601 Z."""
    if isinstance(value, datetime):
        dt = value
    elif isinstance(value, (int, float)) and not isinstance(value, bool):
        if value <= 0:
            raise UpstreamUnavailable("invalid_timestamp")
        dt = datetime.fromtimestamp(float(value), tz=timezone.utc)
    elif isinstance(value, str):
        text = value.strip()
        if not text:
            raise UpstreamUnavailable("invalid_timestamp")
        if text.isdigit():
            dt = datetime.fromtimestamp(int(text), tz=timezone.utc)
        else:
            iso = text.replace("Z", "+00:00")
            try:
                dt = datetime.fromisoformat(iso)
            except ValueError as exc:
                raise UpstreamUnavailable("invalid_timestamp") from exc
            if dt.tzinfo is None:
                dt = dt.replace(tzinfo=timezone.utc)
    else:
        raise UpstreamUnavailable("invalid_timestamp")
    return dt.astimezone(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


def map_interval(provider: str, interval: str) -> str:
    """Map a canonical interval to a provider-native token, or fail explicitly."""
    canon = (interval or "").strip().lower()
    provider_map = INTERVAL_MAP.get(provider.lower())
    if provider_map is None or canon not in provider_map:
        raise UpstreamUnavailable(f"unsupported_interval:{canon}:{provider}")
    return provider_map[canon]


def supported_intervals(provider: str) -> list[str]:
    return list(INTERVAL_MAP.get(provider.lower(), {}))


def parse_interval(interval: str, provider: str) -> str:
    canon = (interval or "1d").strip().lower()
    if canon not in CANONICAL_INTERVALS:
        raise UpstreamUnavailable(f"unsupported_interval:{canon}")
    map_interval(provider, canon)
    return canon


def resolve_window(
    interval: str,
    range_key: str | None,
    start: str | None,
    end: str | None,
    now: datetime | None = None,
) -> tuple[datetime, datetime]:
    """Resolve [start, end) in UTC. Explicit start/end take precedence over range."""
    current = (now or datetime.now(timezone.utc)).astimezone(timezone.utc)
    end_utc = (
        datetime.fromisoformat(normalize_timestamp(end).replace("Z", "+00:00"))
        if end
        else current
    )
    if start:
        start_utc = datetime.fromisoformat(normalize_timestamp(start).replace("Z", "+00:00"))
    else:
        key = (range_key or "1y").strip().lower()
        duration = RANGE_DURATIONS.get(key)
        if duration is None:
            raise UpstreamUnavailable(f"unsupported_range:{key}")
        start_utc = end_utc - duration
    if start_utc >= end_utc:
        raise UpstreamUnavailable("invalid_window:start_must_be_before_end")
    return start_utc, end_utc
