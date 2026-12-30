"""Phase 1/2 HTTP API for market-data provider abstraction and streaming ingest.

Phase 1: historical OHLCV (no live streaming).
Phase 2: single-connection upstream ingest + Redis pub/sub fan-out (no candle
aggregation, no frontend changes). API keys are read from environment variables
only and never echoed in responses.
"""
from __future__ import annotations

from contextlib import asynccontextmanager

from fastapi import FastAPI, HTTPException, Request

from .models import ProviderError, UpstreamUnavailable
from .registry import ProviderRegistry
from .streaming.service import StreamingService


@asynccontextmanager
async def lifespan(app: FastAPI):
    # Ensure state exists even if tests swapped it before startup.
    if not hasattr(app.state, "registry"):
        app.state.registry = ProviderRegistry.from_env()
    if not hasattr(app.state, "streaming"):
        app.state.streaming = StreamingService()
    yield
    streaming = getattr(app.state, "streaming", None)
    if streaming is not None:
        await streaming.close()


app = FastAPI(title="PortfolioRisk Market Data Service", version="0.2.0", lifespan=lifespan)
# Eager defaults so tests can swap app.state.registry without entering lifespan.
app.state.registry = ProviderRegistry.from_env()
app.state.streaming = StreamingService()


def registry(request: Request) -> ProviderRegistry:
    return request.app.state.registry


def streaming(request: Request) -> StreamingService:
    return request.app.state.streaming


@app.get("/health")
def health(request: Request) -> dict[str, object]:
    return {
        "status": "ok",
        "service": "market-data-service",
        "phase": 2,
        "streaming": request.app.state.streaming.status(),
    }


@app.get("/providers")
def providers(request: Request) -> dict[str, object]:
    return {
        "providers": registry(request).describe(),
        "streaming": False,  # quotes/history are delayed/EOD; WS ingest is separate
        "stream": streaming(request).status(),
    }


@app.get("/symbols")
def symbols(request: Request, q: str = "") -> dict[str, object]:
    if len(q.strip()) < 1:
        raise HTTPException(status_code=400, detail="query_required")
    try:
        results = registry(request).search_symbols(q)
    except ProviderError as exc:
        raise HTTPException(status_code=503, detail=exc.reason) from exc
    return {"query": q.strip(), "source": "finnhub", "results": results}


@app.get("/quote/{symbol}")
def quote(symbol: str, request: Request) -> dict[str, object]:
    try:
        return registry(request).get_quote(symbol)
    except UpstreamUnavailable as exc:
        raise HTTPException(status_code=400, detail=exc.reason) from exc
    except ProviderError as exc:
        raise HTTPException(status_code=503, detail=exc.reason) from exc


@app.get("/history/{symbol}")
def history(
    symbol: str,
    request: Request,
    interval: str = "1d",
    range: str | None = None,  # noqa: A002 - matches public API query name
    start: str | None = None,
    end: str | None = None,
    provider: str | None = None,
) -> dict[str, object]:
    try:
        return registry(request).get_history(
            raw_symbol=symbol,
            interval=interval,
            range_key=range,
            start=start,
            end=end,
            provider=provider,
        )
    except UpstreamUnavailable as exc:
        raise HTTPException(status_code=400, detail=exc.reason) from exc


@app.get("/stream/status")
def stream_status(request: Request) -> dict[str, object]:
    return streaming(request).status()


@app.post("/subscriptions")
async def subscribe(request: Request, body: dict[str, object]) -> dict[str, object]:
    symbols = _symbols_from_body(body)
    provider = str(body.get("provider") or "finnhub")
    if not symbols:
        raise HTTPException(status_code=400, detail="symbols_required")
    return await streaming(request).subscribe(symbols, provider=provider)


@app.delete("/subscriptions")
async def unsubscribe(request: Request, body: dict[str, object]) -> dict[str, object]:
    symbols = _symbols_from_body(body)
    provider = str(body.get("provider") or "finnhub")
    if not symbols:
        raise HTTPException(status_code=400, detail="symbols_required")
    return await streaming(request).unsubscribe(symbols, provider=provider)


def _symbols_from_body(body: dict[str, object]) -> list[str]:
    raw = body.get("symbols")
    if not isinstance(raw, list):
        return []
    out: list[str] = []
    for item in raw:
        if isinstance(item, str) and item.strip():
            out.append(item.strip().upper())
    # dedupe preserving order
    return list(dict.fromkeys(out))
