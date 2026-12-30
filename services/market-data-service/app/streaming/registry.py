"""Ref-counted symbol subscription registry.

In-memory only. N watchers on the same symbol => 1 upstream subscription.
Tracks per-provider refcounts: symbol -> {provider: watchers}.
"""
from __future__ import annotations

from dataclasses import dataclass, field
from typing import Iterable


def _norm_symbol(value: str) -> str:
    return (value or "").strip().upper()


def _norm_provider(value: str) -> str:
    return (value or "finnhub").strip().lower() or "finnhub"


@dataclass
class SubscriptionRegistry:
    """Tracks desired symbol subscriptions by reference count per provider."""

    # symbol -> provider -> refcount
    _counts: dict[str, dict[str, int]] = field(default_factory=dict)

    def subscribe(self, symbols: Iterable[str], provider: str = "finnhub") -> list[str]:
        """Increment ref-counts; return symbols that became newly active (count 0->1) for provider."""
        provider = _norm_provider(provider)
        newly_active: list[str] = []
        for raw in symbols:
            symbol = _norm_symbol(raw)
            if not symbol:
                continue
            by_provider = self._counts.setdefault(symbol, {})
            before = by_provider.get(provider, 0)
            by_provider[provider] = before + 1
            if before == 0:
                newly_active.append(symbol)
        return newly_active

    def unsubscribe(self, symbols: Iterable[str], provider: str = "finnhub") -> list[str]:
        """Decrement ref-counts; return symbols that became inactive (count 1->0) for provider."""
        provider = _norm_provider(provider)
        newly_inactive: list[str] = []
        for raw in symbols:
            symbol = _norm_symbol(raw)
            if not symbol:
                continue
            by_provider = self._counts.get(symbol)
            if not by_provider:
                continue
            before = by_provider.get(provider, 0)
            if before <= 1:
                if before == 1:
                    newly_inactive.append(symbol)
                by_provider.pop(provider, None)
            else:
                by_provider[provider] = before - 1
            if not by_provider:
                self._counts.pop(symbol, None)
        return newly_inactive

    def active_symbols(self, provider: str | None = None) -> list[str]:
        if provider is None:
            return sorted(self._counts.keys())
        provider = _norm_provider(provider)
        return sorted(symbol for symbol, providers in self._counts.items() if providers.get(provider, 0) > 0)

    def count(self, symbol: str, provider: str = "finnhub") -> int:
        symbol = _norm_symbol(symbol)
        provider = _norm_provider(provider)
        return self._counts.get(symbol, {}).get(provider, 0)

    def snapshot(self) -> dict[str, dict[str, int]]:
        return {symbol: dict(sorted(providers.items())) for symbol, providers in sorted(self._counts.items())}
