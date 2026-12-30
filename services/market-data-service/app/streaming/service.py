"""Streaming service wiring for the market-data process.

Owns one upstream connection manager per provider (Finnhub equities, Binance crypto,
Yahoo research-only when explicitly enabled). Redis is optional: if REDIS_URL is unset,
ticks are normalized but not published (no fake live claims).
"""
from __future__ import annotations

import logging
import os
from typing import Any, Awaitable, Callable

from .binance_ws import BinanceStreamManager
from .finnhub_ws import FinnhubStreamManager
from .models import Tick
from .redis_bus import NullTickPublisher, RedisTickPublisher, TickPublisher
from .registry import SubscriptionRegistry
from .yahoo_ws import YahooResearchStreamManager

logger = logging.getLogger(__name__)


class _FanoutTickPublisher:
    """Publishes ticks to Redis (if configured) and also forwards to an in-process hook."""

    def __init__(self, inner: TickPublisher, on_tick: Callable[[Tick], Awaitable[None]] | None = None) -> None:
        self._inner = inner
        self._on_tick = on_tick

    async def publish_tick(self, tick: Tick) -> None:
        await self._inner.publish_tick(tick)
        if self._on_tick is not None:
            try:
                await self._on_tick(tick)
            except Exception:
                logger.exception("streaming_tick_hook_failed symbol=%s", tick.symbol)

    async def close(self) -> None:
        await self._inner.close()


def _env_flag(name: str, default: bool = False) -> bool:
    raw = os.environ.get(name)
    if raw is None:
        return default
    return raw.strip().lower() in {"1", "true", "yes", "on"}


class StreamingService:
    def __init__(
        self,
        registry: SubscriptionRegistry | None = None,
        publisher: TickPublisher | None = None,
        on_tick: Callable[[Tick], Awaitable[None]] | None = None,
    ) -> None:
        self.registry = registry or SubscriptionRegistry()
        inner = publisher or self._build_publisher()
        self.publisher: TickPublisher = _FanoutTickPublisher(inner, on_tick=on_tick)
        self.research_enabled = (
            _env_flag("DATA_STREAMING_ALLOW_RESEARCH_SOURCES", False)
            or _env_flag("MARKET_DATA_ALLOW_RESEARCH_STREAM", False)
            or _env_flag("Data__Streaming__AllowResearchSources", False)
        )
        self.finnhub = FinnhubStreamManager(
            api_key=os.environ.get("FINNHUB_API_KEY", ""),
            registry=self.registry,
            publisher=self.publisher,
        )
        self.binance = BinanceStreamManager(
            publisher=self.publisher,
            registry=self.registry,
            ws_url=os.environ.get("BINANCE_WS_URL", "wss://stream.binance.com:9443/ws"),
        )
        self.yahoo: YahooResearchStreamManager | None = None
        if self.research_enabled:
            self.yahoo = YahooResearchStreamManager(publisher=self.publisher, registry=self.registry)
    @property
    def _managers(self) -> dict[str, Any]:
        managers: dict[str, Any] = {"finnhub": self.finnhub, "binance": self.binance}
        if self.yahoo is not None:
            managers["yahoo-research"] = self.yahoo
        return managers

    @staticmethod
    def _build_publisher() -> TickPublisher:
        url = (os.environ.get("REDIS_URL") or "").strip()
        if not url:
            logger.info("streaming_redis_disabled reason=REDIS_URL_not_set")
            return NullTickPublisher()
        try:
            return RedisTickPublisher.from_url(url)
        except Exception:
            logger.exception("streaming_redis_unavailable")
            return NullTickPublisher()

    async def start(self) -> None:
        # Connect lazily on first subscription for each provider (keeps Finnhub invariant).
        return None

    async def stop(self) -> None:
        for manager in self._managers.values():
            stop = getattr(manager, "stop", None)
            if stop is not None:
                await stop()
        await self.publisher.close()

    async def close(self) -> None:
        await self.stop()

    def _manager_for(self, provider: str):
        p = (provider or "").strip().lower()
        manager = self._managers.get(p)
        if manager is None:
            raise ValueError(f"unsupported_stream_provider:{p}")
        return p, manager

    def route_provider(self, symbol: str, requested_provider: str | None = None) -> str:
        from .binance_symbols import is_crypto_symbol
        requested = (requested_provider or "").strip().lower()
        if requested == "yahoo-research":
            if not self.research_enabled:
                raise ValueError("research_source_disabled")
            return "yahoo-research"
        if is_crypto_symbol(symbol):
            if requested and requested != "binance":
                raise ValueError(f"crypto_symbol_requires_binance:{symbol}")
            return "binance"
        # equities/default
        if requested in {"", "finnhub"}:
            return "finnhub"
        if requested == "binance":
            raise ValueError(f"equity_symbol_requires_finnhub:{symbol}")
        if requested == "yahoo-research":
            raise ValueError("research_source_disabled")
        raise ValueError(f"unsupported_stream_provider:{requested}")

    async def subscribe(self, symbols: list[str], provider: str = "finnhub") -> dict[str, Any]:
        # route per symbol (no silent substitution)
        routed: dict[str, list[str]] = {}
        for raw in symbols:
            sym = (raw or "").strip().upper()
            if not sym:
                continue
            p = self.route_provider(sym, provider)
            routed.setdefault(p, []).append(sym)
        newly_all: list[str] = []
        active_all: list[str] = []
        for p, syms in routed.items():
            _, manager = self._manager_for(p)
            result = await manager.subscribe(syms)
            if isinstance(result, dict):
                newly_all.extend(result.get("subscribed") or [])
                active_all.extend(result.get("active") or [])
            else:
                newly_all.extend(result or [])
                active_all.extend(self.registry.active_symbols(provider=p))
        # de-dupe
        return {
            "provider": provider,
            "subscribed": sorted(set(newly_all)),
            "active": sorted(set(active_all)),
            "routed": {k: sorted(set(v)) for k, v in routed.items()},
        }

    async def unsubscribe(self, symbols: list[str], provider: str = "finnhub") -> dict[str, Any]:
        routed: dict[str, list[str]] = {}
        for raw in symbols:
            sym = (raw or "").strip().upper()
            if not sym:
                continue
            p = self.route_provider(sym, provider)
            routed.setdefault(p, []).append(sym)
        removed_all: list[str] = []
        active_all: list[str] = []
        for p, syms in routed.items():
            _, manager = self._manager_for(p)
            result = await manager.unsubscribe(syms)
            if isinstance(result, dict):
                removed_all.extend(result.get("unsubscribed") or [])
                active_all.extend(result.get("active") or [])
            else:
                removed_all.extend(result or [])
                active_all.extend(self.registry.active_symbols(provider=p))
        return {
            "provider": provider,
            "unsubscribed": sorted(set(removed_all)),
            "active": sorted(set(active_all)),
            "routed": {k: sorted(set(v)) for k, v in routed.items()},
        }

    def status(self) -> dict[str, Any]:
        providers = []
        for name, manager in self._managers.items():
            health = manager.health.to_dict()
            health["assetClasses"] = ["crypto"] if name == "binance" else (["research"] if name == "yahoo-research" else ["equity"])
            health["delayed"] = False if name == "binance" else (True if name == "finnhub" else True)
            health["source"] = "binance" if name == "binance" else ("yahoo-research" if name == "yahoo-research" else "finnhub")
            health["researchOnly"] = name == "yahoo-research"
            providers.append(health)
        any_active = any(len(self.registry.active_symbols(provider=name)) > 0 for name in self._managers.keys())
        return {
            "streaming": True,  # service is available; per-provider state shows actual connectivity
            "active": any_active,
            "providers": providers,
            "subscriptions": self.registry.snapshot(),
            "redis": "configured" if not isinstance(getattr(self.publisher, "_inner", self.publisher), NullTickPublisher) else "not_configured",
            "channels": {"perSymbol": "market:tick:{SYMBOL}", "fanout": "market:tick:all"},
        }
