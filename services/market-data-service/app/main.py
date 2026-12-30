"""Phase 1/2 HTTP API for market-data provider abstraction and streaming ingest.

Phase 1: historical OHLCV (no live streaming).
Phase 2: single-connection upstream ingest + Redis pub/sub fan-out (no candle
aggregation, no frontend changes). API keys are read from environment variables
only and never echoed in responses.
"""
from __future__ import annotations

from contextlib import asynccontextmanager

from fastapi import FastAPI, HTTPException, Request

from .candles.service import CandleAggregationService
from .models import ProviderError, UpstreamUnavailable
from .registry import ProviderRegistry
from .streaming.service import StreamingService


def _build_services(registry: ProviderRegistry | None = None) -> tuple[ProviderRegistry, CandleAggregationService, StreamingService]:
    reg = registry or ProviderRegistry.from_env()
    candles = CandleAggregationService(reg)
    streaming = StreamingService(on_tick=candles.handle_tick)
    candles.set_active_symbols_provider(lambda: streaming.registry.active_symbols())
    # On reconnect, reconcile recent window for active symbols (no fabricated fills).
    streaming.finnhub._on_reconnected = candles.reconcile_active_symbols  # type: ignore[attr-defined]
    streaming.binance._on_reconnected = candles.reconcile_active_symbols  # type: ignore[attr-defined]
    if streaming.yahoo is not None:
        streaming.yahoo._on_reconnected = candles.reconcile_active_symbols  # type: ignore[attr-defined]
    return reg, candles, streaming


@asynccontextmanager
async def lifespan(app: FastAPI):
    # Ensure state exists even if tests swapped it before startup.
    if not hasattr(app.state, "registry"):
        app.state.registry = ProviderRegistry.from_env()
    if not hasattr(app.state, "candles") or not hasattr(app.state, "streaming"):
        reg, candles, stream = _build_services(app.state.registry)
        app.state.registry = reg
        app.state.candles = candles
        app.state.streaming = stream
    yield
    streaming = getattr(app.state, "streaming", None)
    candles = getattr(app.state, "candles", None)
    if streaming is not None:
        await streaming.close()
    if candles is not None:
        await candles.close()


app = FastAPI(title="PortfolioRisk Market Data Service", version="0.3.0", lifespan=lifespan)
# Eager defaults so tests can swap app.state.registry without entering lifespan.
app.state.registry, app.state.candles, app.state.streaming = _build_services()


def registry(request: Request) -> ProviderRegistry:
    return request.app.state.registry


def streaming(request: Request) -> StreamingService:
    return request.app.state.streaming


def candles(request: Request):
    return request.app.state.candles


@app.get("/health")
def health(request: Request) -> dict[str, object]:
    return {
        "status": "ok",
        "service": "market-data-service",
        "phase": 3,
        "streaming": request.app.state.streaming.status(),
        "candles": request.app.state.candles.status(),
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
    try:
        return await streaming(request).subscribe(symbols, provider=provider)
    except ValueError as exc:
        raise HTTPException(status_code=400, detail=str(exc)) from exc


@app.delete("/subscriptions")
async def unsubscribe(request: Request, body: dict[str, object]) -> dict[str, object]:
    symbols = _symbols_from_body(body)
    provider = str(body.get("provider") or "finnhub")
    if not symbols:
        raise HTTPException(status_code=400, detail="symbols_required")
    try:
        return await streaming(request).unsubscribe(symbols, provider=provider)
    except ValueError as exc:
        raise HTTPException(status_code=400, detail=str(exc)) from exc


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
