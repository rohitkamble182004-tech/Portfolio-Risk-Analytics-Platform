"""Phase 1 HTTP API for market-data provider abstraction and historical OHLCV.

Internal-only service (no live streaming, no EOD risk math changes).
API keys are read from environment variables only and never echoed in responses.
"""

from __future__ import annotations

from fastapi import FastAPI, HTTPException, Request

from .models import ProviderError, UpstreamUnavailable
from .registry import ProviderRegistry

app = FastAPI(title="PortfolioRisk Market Data Service (Phase 1)", version="0.1.0")
app.state.registry = ProviderRegistry.from_env()


def registry(request: Request) -> ProviderRegistry:
    return request.app.state.registry


@app.get("/health")
def health() -> dict[str, object]:
    return {"status": "ok", "service": "market-data-service", "phase": 1, "streaming": False}


@app.get("/providers")
def providers(request: Request) -> dict[str, object]:
    return {"providers": registry(request).describe(), "streaming": False}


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
