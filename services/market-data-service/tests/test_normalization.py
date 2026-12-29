"""Interval mapping, symbol and UTC timestamp normalization tests."""

from datetime import datetime, timezone

import pytest

from app.models import UpstreamUnavailable
from app.normalization import (
    CANONICAL_INTERVALS,
    INTERVAL_MAP,
    map_interval,
    normalize_symbol,
    normalize_timestamp,
    parse_interval,
    resolve_window,
    supported_intervals,
)


@pytest.mark.parametrize("interval", ["1m", "5m", "15m", "30m", "1h", "4h", "1d", "1w"])
def test_all_canonical_intervals_map_for_twelvedata(interval):
    assert interval in CANONICAL_INTERVALS
    assert map_interval("twelvedata", interval) == INTERVAL_MAP["twelvedata"][interval]
    assert supported_intervals("twelvedata") == list(CANONICAL_INTERVALS)


@pytest.mark.parametrize(
    ("interval", "expected"),
    [("1m", "1"), ("5m", "5"), ("15m", "15"), ("30m", "30"), ("1h", "60"), ("1d", "D"), ("1w", "W")],
)
def test_finnhub_interval_map(interval, expected):
    assert map_interval("finnhub", interval) == expected
    assert "4h" not in supported_intervals("finnhub")


@pytest.mark.parametrize("interval", ["2h", "1Y", "tick"])
def test_unsupported_interval_fails_explicitly(interval):
    with pytest.raises(UpstreamUnavailable, match="unsupported_interval"):
        parse_interval(interval, "twelvedata")


def test_empty_interval_defaults_to_daily():
    assert parse_interval("", "twelvedata") == "1d"


def test_unsupported_interval_for_provider_fails_explicitly():
    with pytest.raises(UpstreamUnavailable, match="unsupported_interval:4h:finnhub"):
        map_interval("finnhub", "4h")


@pytest.mark.parametrize(("raw", "expected"), [(" aapl ", "AAPL"), ("brk.b", "BRK.B"), ("msft", "MSFT")])
def test_normalize_symbol(raw, expected):
    assert normalize_symbol(raw) == expected


@pytest.mark.parametrize("raw", ["", "../etc/passwd", "AAPL;DROP", "A" * 40, "  "])
def test_normalize_symbol_rejects_unsafe(raw):
    with pytest.raises(UpstreamUnavailable, match="invalid_symbol"):
        normalize_symbol(raw)


@pytest.mark.parametrize(
    ("raw", "expected"),
    [
        (1798146000, "2026-12-24T21:00:00Z"),
        ("1798146000", "2026-12-24T21:00:00Z"),
        ("2026-12-24T23:00:00+02:00", "2026-12-24T21:00:00Z"),
        ("2026-12-24T21:00:00Z", "2026-12-24T21:00:00Z"),
        ("2026-12-24", "2026-12-24T00:00:00Z"),
    ],
)
def test_normalize_timestamp_to_utc(raw, expected):
    assert normalize_timestamp(raw) == expected


@pytest.mark.parametrize("raw", ["", "not-a-date", -1, None])
def test_normalize_timestamp_rejects_invalid(raw):
    with pytest.raises(UpstreamUnavailable, match="invalid_timestamp"):
        normalize_timestamp(raw)


def test_resolve_window_range_and_explicit_bounds():
    now = datetime(2026, 12, 24, 17, 0, tzinfo=timezone.utc)
    start, end = resolve_window("1d", "1y", None, None, now=now)
    assert start.strftime("%Y-%m-%d") == "2025-12-24"
    assert end.strftime("%Y-%m-%dT%H:%M:%SZ") == "2026-12-24T17:00:00Z"
    s2, e2 = resolve_window("1d", None, "2026-01-01", "2026-01-31")
    assert s2.strftime("%Y-%m-%d") == "2026-01-01"
    assert e2.strftime("%Y-%m-%d") == "2026-01-31"
    with pytest.raises(UpstreamUnavailable, match="unsupported_range"):
        resolve_window("1d", "2y", None, None)
    with pytest.raises(UpstreamUnavailable, match="invalid_window"):
        resolve_window("1d", None, "2026-02-01", "2026-01-01")
