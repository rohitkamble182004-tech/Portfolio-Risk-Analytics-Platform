from __future__ import annotations

import asyncio

from fastapi.testclient import TestClient

from app.main import app
from app.streaming.finnhub_ws import FinnhubStreamManager
from app.streaming.redis_bus import NullTickPublisher
from app.streaming.registry import SubscriptionRegistry


class FakeSocketFactory:
    def __init__(self) -> None:
        self.connect_calls = 0

    async def __call__(self, url: str):
        self.connect_calls += 1

        class _WS:
            sent: list[str] = []
            async def send(self, message): self.sent.append(message)
            def __aiter__(self): return self
            async def __anext__(self):
                await asyncio.sleep(3600)
                raise StopAsyncIteration
            async def close(self): return None

        return _WS()


def test_subscription_endpoints_dedupe_and_report_status():
    with TestClient(app) as client:
        factory = FakeSocketFactory()
        svc = client.app.state.streaming
        svc.registry = SubscriptionRegistry()
        svc.publisher = NullTickPublisher()
        svc.finnhub = FinnhubStreamManager(
            api_key="test-token",
            registry=svc.registry,
            publisher=svc.publisher,
            ws_factory=factory,
            backoff_base_seconds=0.01,
            backoff_max_seconds=0.02,
        )

        r1 = client.post("/subscriptions", json={"symbols": ["AAPL", "aapl", "MSFT"]})
        assert r1.status_code == 200
        body1 = r1.json()
        assert body1["subscribed"] == ["AAPL", "MSFT"]
        assert body1["active"] == ["AAPL", "MSFT"]

        r2 = client.post("/subscriptions", json={"symbols": ["AAPL"]})  # second watcher
        assert r2.status_code == 200
        assert r2.json()["subscribed"] == []  # no new upstream sub
        assert svc.registry.count("AAPL") == 2

        status = client.get("/stream/status")
        assert status.status_code == 200
        s = status.json()
        assert s["subscriptions"] == {"AAPL": {"finnhub": 2}, "MSFT": {"finnhub": 1}}
        assert s["channels"]["fanout"] == "market:tick:all"

        r3 = client.request("DELETE", "/subscriptions", json={"symbols": ["AAPL"]})
        assert r3.status_code == 200
        assert r3.json()["unsubscribed"] == []
        r4 = client.request("DELETE", "/subscriptions", json={"symbols": ["AAPL"]})
        assert r4.status_code == 200
        assert r4.json()["unsubscribed"] == ["AAPL"]

        # clean up running task
        asyncio.run(svc.finnhub.stop())
