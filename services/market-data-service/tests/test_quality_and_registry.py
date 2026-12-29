"""Quality gate and provider registry routing tests."""

from datetime import datetime, timedelta, timezone

import httpx
import pytest

from app.adapters import FinnhubAdapter
from app.models import Candle, Quote, UpstreamUnavailable
from app.quality import evaluate_quality
from app.registry import ProviderRegistry

START = "2026-01-01T00:00:00Z"
END = "2026-02-01T00:00:00Z"


def make_candles(count=30, flat=False, duplicate=False, non_positive=False) -> list[Candle]:
    base = datetime(2026, 1, 1, tzinfo=timezone.utc)
    out = []
    for i in range(count):
        close = 100.0 if flat else 100.0 + i * 0.5 + (i % 3) * 0.7
        if non_positive and i == 5:
            close = 0.0
        out.append(
            Candle(
                t=(base + timedelta(days=i if not duplicate else i // 2)).strftime("%Y-%m-%dT%H:%M:%SZ"),
                o=close - 0.2,
                h=close + 0.4,
                l=close - 0.4,
                c=close,
                v=1000 + i,
            )
        )
    return out


class FakeAdapter:
    def __init__(self, candles=None, error=None, source="fake", name="fake"):
        self.name = name
        self.source = source
        self.research_only = False
        self._candles = candles or []
        self._error = error

    def get_history(self, symbol, interval, start, end):
        if self._error:
            raise self._error
        return self._candles

    def get_quote(self, symbol):
        return Quote(symbol, 100.0, "USD", START, "ok", self.source, True, None)

    def search(self, query):
        return [{"symbol": "AAPL", "description": "Apple Inc", "type": "Common Stock", "currency": "USD"}]

    def health(self):
        return {"configured": True, "ready": True, "status": "ok"}


def test_quality_accepts_varied_series():
    result = evaluate_quality(make_candles())
    assert result.is_degraded is False
    assert result.reason is None


def make_near_zero_variance_candles(count=30) -> list[Candle]:
    base = datetime(2026, 1, 1, tzinfo=timezone.utc)
    return [
        Candle(
            t=(base + timedelta(days=i)).strftime("%Y-%m-%dT%H:%M:%SZ"),
            o=100.0,
            h=100.0,
            l=100.0,
            c=100.0 + (1e-6 if i % 2 else -1e-6),
            v=100,
        )
        for i in range(count)
    ]


@pytest.mark.parametrize(
    ("candles", "reason_prefix"),
    [
        (make_candles(5), "insufficient_bars"),
        (make_candles(30, flat=True), "stale_flat_series"),
        (make_near_zero_variance_candles(), "near_zero_variance"),
        (make_candles(30, duplicate=True), "duplicate_dates_ratio"),
        (make_candles(30, non_positive=True), "non_positive_close"),
    ],
)
def test_quality_rejects_degraded_series(candles, reason_prefix):
    result = evaluate_quality(candles)
    assert result.is_degraded is True
    assert result.reason.startswith(reason_prefix)


def test_registry_discloses_fallback_from_finnhub_premium():
    finnhub = FinnhubAdapter(
        "test-token",
        candles_enabled=True,
        transport=httpx.MockTransport(lambda _: httpx.Response(403, json={"error": "You don't have access to this resource."})),
    )
    twelvedata = FakeAdapter(make_candles(), source="twelvedata", name="twelvedata")
    registry = ProviderRegistry(
        providers={"finnhub": finnhub, "twelvedata": twelvedata},
        quote_provider="finnhub",
        history_order=["finnhub", "twelvedata"],
    )
    result = registry.get_history("AAPL", "1d", "1y")
    assert result["status"] == "ok"
    assert result["source"] == "twelvedata"
    assert result["provider"] == "twelvedata"
    assert result["delayed"] is True
    assert len(result["candles"]) == 30
    assert result["attempts"][0]["status"] == "premium_required"


def test_registry_falls_back_from_degraded_series():
    flat = FakeAdapter(make_candles(flat=True), source="flat-source", name="flat-source")
    research = FakeAdapter(make_candles(), source="yahoo-research", name="yahoo-research")
    registry = ProviderRegistry(
        providers={"flat-source": flat, "yahoo-research": research},
        quote_provider="finnhub",
        history_order=["flat-source", "yahoo-research"],
    )
    result = registry.get_history("AAPL", "1d", "1y")
    assert result["status"] == "ok"
    assert result["source"] == "yahoo-research"
    assert result["attempts"][0]["status"] == "insufficient_data"


def test_explicit_provider_403_returns_premium_required_with_empty_candles():
    finnhub = FinnhubAdapter(
        "test-token",
        candles_enabled=True,
        transport=httpx.MockTransport(lambda _: httpx.Response(403, json={"error": "You don't have access to this resource."})),
    )
    registry = ProviderRegistry(
        providers={"finnhub": finnhub}, quote_provider="finnhub", history_order=["finnhub"]
    )
    result = registry.get_history("AAPL", "1d", "1y", provider="finnhub")
    assert result["status"] == "premium_required"
    assert result["candles"] == []
    assert result["quality"]["isDegraded"] is True


def test_all_degraded_returns_insufficient_data_not_ok():
    flat = FakeAdapter(make_candles(flat=True), source="flat", name="flat")
    registry = ProviderRegistry(providers={"flat": flat}, quote_provider="finnhub", history_order=["flat"])
    result = registry.get_history("AAPL", "1d", "1y")
    assert result["status"] == "insufficient_data"
    assert result["candles"] == []
    assert result["quality"]["isDegraded"] is True
    assert result["quality"]["reason"].startswith("stale_flat_series")
    assert len(result["attempts"]) == 1


def test_unsupported_interval_is_explicit():
    registry = ProviderRegistry(
        providers={"finnhub": FinnhubAdapter("test-token")},
        quote_provider="finnhub",
        history_order=["finnhub"],
    )
    result = registry.get_history("AAPL", "4h", "1y", provider="finnhub")
    assert result["status"] == "unavailable"
    assert result["reason"] == "unsupported_interval:4h"
    assert result["candles"] == []


def test_describe_reports_health_and_supported_intervals():
    registry = ProviderRegistry(
        providers={"finnhub": FinnhubAdapter("")},
        quote_provider="finnhub",
        history_order=["finnhub"],
    )
    described = registry.describe()
    assert described[0]["name"] == "finnhub"
    assert described[0]["health"]["status"] == "missing_api_key"
    assert "1m" in described[0]["supportedIntervals"]
    assert "4h" not in described[0]["supportedIntervals"]


def test_invalid_symbol_raises():
    registry = ProviderRegistry(providers={}, quote_provider="finnhub", history_order=[])
    with pytest.raises(UpstreamUnavailable, match="invalid_symbol"):
        registry.get_quote("../secret")
