"""Adapter unit tests with mock HTTP transports (no live network or secrets)."""

import json

import httpx
import pytest

from app.adapters import FinnhubAdapter, TwelveDataAdapter, YahooResearchAdapter
from app.adapters.base import ProviderAdapter
from app.models import InvalidApiKey, PremiumRequired, RateLimited, UpstreamUnavailable

START = "2026-01-01T00:00:00Z"
END = "2026-02-01T00:00:00Z"


def transport_for(handler):
    return httpx.MockTransport(handler)


def json_response(payload, status_code=200):
    return httpx.Response(status_code, json=payload)


def test_protocol_implemented_by_all_adapters():
    assert isinstance(FinnhubAdapter("test-token"), ProviderAdapter)
    assert isinstance(TwelveDataAdapter("test-token"), ProviderAdapter)
    assert isinstance(YahooResearchAdapter(), ProviderAdapter)


def test_finnhub_quote_real_payload_normalized_as_delayed():
    def handler(request: httpx.Request):
        assert request.url.path.endswith("/quote")
        assert request.url.params["symbol"] == "AAPL"
        assert request.url.params["token"] == "test-token"
        return json_response({"c": 345.67, "d": 3.24, "pc": 342.43, "t": 1798146000})

    adapter = FinnhubAdapter("test-token", transport=transport_for(handler))
    quote = adapter.get_quote("aapl")
    assert quote.symbol == "AAPL"
    assert quote.price == 345.67
    assert quote.as_of_utc == "2026-12-24T21:00:00Z"
    assert quote.status == "ok"
    assert quote.source == "finnhub"
    assert quote.delayed is True


def test_finnhub_quote_zero_price_returns_unavailable():
    adapter = FinnhubAdapter("test-token", transport=transport_for(lambda _: json_response({"c": 0, "t": 0})))
    with pytest.raises(UpstreamUnavailable, match="no_quote_data"):
        adapter.get_quote("NOSUCH")


@pytest.mark.parametrize("status_code", [401, 403])
def test_finnhub_quote_auth_failure(status_code):
    adapter = FinnhubAdapter("test-token", transport=transport_for(lambda _: json_response({"error": "forbidden"}, status_code)))
    with pytest.raises(InvalidApiKey):
        adapter.get_quote("AAPL")


def test_finnhub_quote_rate_limit():
    adapter = FinnhubAdapter("test-token", transport=transport_for(lambda _: json_response({}, 429)))
    with pytest.raises(RateLimited):
        adapter.get_quote("AAPL")


def test_finnhub_candles_403_maps_to_premium_required():
    seen = {}

    def handler(request: httpx.Request):
        seen["path"] = request.url.path
        seen["resolution"] = request.url.params["resolution"]
        return json_response({"error": "You don't have access to this resource."}, 403)

    adapter = FinnhubAdapter("test-token", candles_enabled=True, transport=transport_for(handler))
    with pytest.raises(PremiumRequired, match="premium"):
        adapter.get_history("AAPL", "1d", START, END)
    assert seen["path"].endswith("/stock/candle")
    assert seen["resolution"] == "D"


def test_finnhub_candles_disabled_maps_to_premium_required():
    adapter = FinnhubAdapter("test-token", candles_enabled=False)
    with pytest.raises(PremiumRequired):
        adapter.get_history("AAPL", "1d", START, END)


def test_finnhub_candles_success_normalizes_utc():
    def handler(request: httpx.Request):
        assert request.url.params["resolution"] == "60"
        return json_response(
            {
                "s": "ok",
                "t": [1767225600, 1767312000],
                "o": [100.0, 101.0],
                "h": [102.0, 103.0],
                "l": [99.0, 100.0],
                "c": [101.0, 102.5],
                "v": [1000, 1200],
            }
        )

    adapter = FinnhubAdapter("test-token", candles_enabled=True, transport=transport_for(handler))
    candles = adapter.get_history("AAPL", "1h", START, END)
    assert [c.t for c in candles] == ["2026-01-01T00:00:00Z", "2026-01-02T00:00:00Z"]
    assert candles[1].to_dict() == {"t": "2026-01-02T00:00:00Z", "o": 101.0, "h": 103.0, "l": 100.0, "c": 102.5, "v": 1200.0}


def test_finnhub_search_normalizes_symbols():
    def handler(request: httpx.Request):
        assert request.url.path.endswith("/search")
        return json_response(
            {
                "count": 2,
                "result": [
                    {"symbol": "AAPL", "description": "Apple Inc", "type": "Common Stock"},
                    {"symbol": "bad;symbol", "description": "Injected", "type": "Common Stock"},
                ],
            }
        )

    adapter = FinnhubAdapter("test-token", transport=transport_for(handler))
    result = adapter.search("app")
    assert len(result) == 1
    assert result[0]["symbol"] == "AAPL"
    assert result[0]["description"] == "Apple Inc"


def test_twelvedata_interval_mapping_and_utc_normalization():
    seen = {}

    def handler(request: httpx.Request):
        seen["interval"] = request.url.params["interval"]
        return json_response(
            {
                "status": "ok",
                "values": [
                    {"datetime": "2026-01-02 00:00:00", "open": "101", "high": "103", "low": "100", "close": "102.5", "volume": "1200"},
                    {"datetime": "2026-01-01 00:00:00", "open": "100", "high": "102", "low": "99", "close": "101", "volume": "1000"},
                ],
            }
        )

    adapter = TwelveDataAdapter("test-token", transport=transport_for(handler))
    candles = adapter.get_history("AAPL", "4h", START, END)
    assert seen["interval"] == "4h"
    assert [c.t for c in candles] == ["2026-01-01T00:00:00Z", "2026-01-02T00:00:00Z"]
    assert candles[0].o == 100.0 and candles[1].c == 102.5


def test_twelvedata_credit_limit_maps_to_rate_limited():
    adapter = TwelveDataAdapter(
        "test-token",
        transport=transport_for(lambda _: json_response({"status": "error", "message": "API credits exhausted"})),
    )
    with pytest.raises(RateLimited):
        adapter.get_history("AAPL", "1d", START, END)


def test_twelvedata_quote():
    def handler(request: httpx.Request):
        assert request.url.path.endswith("/quote")
        return json_response({"symbol": "AAPL", "close": "345.67", "datetime": "2026-12-24", "currency": "USD"})

    adapter = TwelveDataAdapter("test-token", transport=transport_for(handler))
    quote = adapter.get_quote("AAPL")
    assert quote.price == 345.67
    assert quote.status == "ok"
    assert quote.delayed is True


def test_yahoo_adapter_is_research_only_tagged():
    class FakeFrame:
        empty = False
        columns = ["Open", "High", "Low", "Close", "Volume"]

        def iterrows(self):
            return iter(
                [
                    ("2026-01-01T00:00:00Z", {"Open": 100, "High": 102, "Low": 99, "Close": 101, "Volume": 1000}),
                ]
            )

    seen = {}

    def downloader(symbol, interval, start, end):
        seen.update(symbol=symbol, interval=interval)
        return FakeFrame()

    adapter = YahooResearchAdapter(downloader=downloader)
    candles = adapter.get_history("aapl", "1h", START, END)
    assert seen == {"symbol": "AAPL", "interval": "60m"}
    assert adapter.source == "yahoo-research"
    assert adapter.research_only is True
    assert candles[0].t == "2026-01-01T00:00:00Z"
    quote = adapter.get_quote("AAPL")
    assert quote.status == "unavailable"
    assert quote.price is None
    assert quote.reason == "research_only_no_quote"


def test_finnhub_400_error_body_does_not_leak_token():
    def handler(request: httpx.Request):
        return httpx.Response(400, content=json.dumps({"error": "bad request"}))

    adapter = FinnhubAdapter("super-secret-token", transport=transport_for(handler))
    with pytest.raises(UpstreamUnavailable) as exc:
        adapter.get_quote("AAPL")
    assert "super-secret-token" not in str(exc.value)
