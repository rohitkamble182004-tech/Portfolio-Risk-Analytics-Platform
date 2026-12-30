"""HTTP contract tests for the market-data service."""

import pytest
from fastapi.testclient import TestClient

from app.main import app
from app.registry import ProviderRegistry
from tests.test_quality_and_registry import FakeAdapter, make_candles


@pytest.fixture
def client():
    original = app.state.registry
    app.state.registry = ProviderRegistry(
        providers={
            "finnhub": FakeAdapter(source="finnhub", name="finnhub"),
            "twelvedata": FakeAdapter(make_candles(), source="twelvedata", name="twelvedata"),
        },
        quote_provider="finnhub",
        history_order=["twelvedata"],
    )
    with TestClient(app) as test_client:
        yield test_client
    app.state.registry = original


def test_health(client):
    response = client.get("/health")
    assert response.status_code == 200
    body = response.json()
    assert body["status"] == "ok"
    assert body["service"] == "market-data-service"
    assert body["phase"] == 3
    assert body["streaming"]["streaming"] is True
    assert "candles" in body
    assert body["candles"]["channels"]["close"] == "market:candle:{SYMBOL}:{INTERVAL}"
    assert body["streaming"]["channels"]["fanout"] == "market:tick:all"


def test_providers_lists_intervals_and_health(client):
    response = client.get("/providers")
    assert response.status_code == 200
    names = {p["name"]: p for p in response.json()["providers"]}
    assert "1m" in names["finnhub"]["supportedIntervals"]
    assert "4h" in names["twelvedata"]["supportedIntervals"]
    assert names["finnhub"]["quoteSupported"] is True
    assert names["finnhub"]["health"]["ready"] is True
    assert response.json()["streaming"] is False


def test_history_contract_ok(client):
    response = client.get("/history/AAPL", params={"interval": "1h", "range": "1y"})
    assert response.status_code == 200
    body = response.json()
    assert body["symbol"] == "AAPL"
    assert body["interval"] == "1h"
    assert body["status"] == "ok"
    assert body["source"] == "twelvedata"
    assert body["delayed"] is True
    assert body["quality"]["isDegraded"] is False
    assert len(body["candles"]) == 30
    assert set(body["candles"][0]) == {"t", "o", "h", "l", "c", "v"}
    assert body["candles"][0]["t"].endswith("Z")


def test_history_invalid_interval_returns_400(client):
    response = client.get("/history/AAPL", params={"interval": "2h"})
    assert response.status_code == 400
    assert "unsupported_interval" in response.json()["detail"]


def test_history_degraded_never_ok(client):
    app.state.registry = ProviderRegistry(
        providers={"twelvedata": FakeAdapter(make_candles(flat=True), source="twelvedata", name="twelvedata")},
        quote_provider="finnhub",
        history_order=["twelvedata"],
    )
    response = client.get("/history/AAPL", params={"interval": "1d", "range": "1y"})
    assert response.status_code == 200
    body = response.json()
    assert body["status"] == "insufficient_data"
    assert body["candles"] == []
    assert body["quality"]["isDegraded"] is True


def test_quote_contract(client):
    response = client.get("/quote/aapl")
    assert response.status_code == 200
    body = response.json()
    assert body["symbol"] == "AAPL"
    assert body["status"] == "ok"
    assert body["delayed"] is True


def test_symbols_contract(client):
    response = client.get("/symbols", params={"q": "AA"})
    assert response.status_code == 200
    assert "results" in response.json()


@pytest.mark.parametrize("url", ["/history/BAD%3BSYMBOL", "/quote/BAD%3BSYMBOL"])
def test_invalid_symbol_returns_400(client, url):
    response = client.get(url)
    assert response.status_code == 400
    assert "invalid_symbol" in response.json()["detail"]
