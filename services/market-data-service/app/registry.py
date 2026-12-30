"""Provider registry and quality-gated historical series router."""

from __future__ import annotations

import os
from dataclasses import dataclass

from .adapters import BinanceAdapter, FinnhubAdapter, ProviderAdapter, TwelveDataAdapter, YahooResearchAdapter
from .models import InvalidApiKey, ProviderError, ProviderStatus, UpstreamUnavailable
from .normalization import (
    CANONICAL_INTERVALS,
    normalize_symbol,
    resolve_window,
    supported_intervals,
)
from .quality import QualityResult, evaluate_quality


@dataclass(frozen=True)
class ProviderDescriptor:
    name: str
    source: str
    research_only: bool
    supported_intervals: tuple[str, ...]
    quote_supported: bool
    history_supported: bool
    health: dict[str, object]

    def to_dict(self) -> dict[str, object]:
        return {
            "name": self.name,
            "source": self.source,
            "researchOnly": self.research_only,
            "supportedIntervals": list(self.supported_intervals),
            "quoteSupported": self.quote_supported,
            "historySupported": self.history_supported,
            "health": self.health,
        }


class ProviderRegistry:
    """Discloses actual provider used; never substitutes silently or fabricates values."""

    def __init__(
        self,
        providers: dict[str, ProviderAdapter],
        quote_provider: str,
        history_order: list[str],
    ) -> None:
        self.providers = providers
        self.quote_provider = quote_provider
        self.history_order = [name for name in history_order if name in providers]

    @classmethod
    def from_env(cls) -> ProviderRegistry:
        finnhub = FinnhubAdapter(
            api_key=os.environ.get("FINNHUB_API_KEY", ""),
            base_url=os.environ.get("FINNHUB_BASE_URL", "https://finnhub.io/api/v1"),
            candles_enabled=os.environ.get("FINNHUB_CANDLES_ENABLED", "false").lower() == "true",
        )
        twelvedata = TwelveDataAdapter(
            api_key=os.environ.get("TWELVEDATA_API_KEY", "")
            or os.environ.get("Data__TwelveData__ApiKey", ""),
            base_url=os.environ.get("TWELVEDATA_BASE_URL", "https://api.twelvedata.com"),
        )
        yahoo = YahooResearchAdapter()
        binance = BinanceAdapter(
            base_url=os.environ.get("BINANCE_BASE_URL", "https://api.binance.com"),
        )
        providers: dict[str, ProviderAdapter] = {
            finnhub.name: finnhub,
            twelvedata.name: twelvedata,
            yahoo.name: yahoo,
            binance.name: binance,
        }
        quote_provider = "finnhub"
        preferred = os.environ.get("MARKET_DATA_HISTORY_PROVIDER", "").strip().lower()
        if not preferred:
            preferred = "twelvedata" if twelvedata.api_key else "yahoo-research"
        fallbacks = [
            part.strip().lower()
            for part in os.environ.get("MARKET_DATA_HISTORY_FALLBACK", "yahoo-research").split(",")
            if part.strip()
        ]
        order = [preferred, *fallbacks, "yahoo-research"]
        deduped = list(dict.fromkeys(name for name in order if name in providers))
        return cls(providers=providers, quote_provider=quote_provider, history_order=deduped)

    @staticmethod
    def _intervals_for(name: str) -> tuple[str, ...] | list[str]:
        # Unknown/custom adapters support the canonical interval set; known providers
        # advertise their exact native coverage (e.g. Finnhub has no 4h resolution).
        return supported_intervals(name) or CANONICAL_INTERVALS

    def describe(self) -> list[dict[str, object]]:
        out: list[dict[str, object]] = []
        for name, adapter in self.providers.items():
            health = adapter.health() if hasattr(adapter, "health") else {"configured": True, "ready": True, "status": "ok"}
            asset_classes = ["equity"]
            if name == "binance":
                asset_classes = ["crypto"]
            elif name == "yahoo-research":
                asset_classes = ["equity", "crypto", "fx", "research"]
            out.append(
                ProviderDescriptor(
                    name=name,
                    source=adapter.source,
                    research_only=adapter.research_only,
                    supported_intervals=tuple(self._intervals_for(name)),
                    quote_supported=name in {self.quote_provider, "binance"},
                    history_supported=bool(self._intervals_for(name)),
                    health=health,
                ).to_dict() | {"assetClasses": asset_classes}
            )
        return out

    @staticmethod
    def is_crypto_symbol(symbol: str) -> bool:
        from .streaming.binance_symbols import is_crypto_symbol
        return is_crypto_symbol(symbol)

    def route_stream_provider(self, symbol: str, *, research: bool = False, requested: str | None = None) -> str:
        """Route by asset class. No silent substitution."""
        from .streaming.binance_symbols import is_crypto_symbol
        sym = normalize_symbol(symbol)
        req = (requested or "").strip().lower()
        if research:
            if req and req != "yahoo-research":
                raise UpstreamUnavailable(f"research_mode_requires_yahoo_research:{req}")
            return "yahoo-research"
        if is_crypto_symbol(sym):
            if req and req != "binance":
                raise UpstreamUnavailable(f"crypto_symbol_requires_binance:{sym}")
            return "binance"
        # default equities path
        if req and req not in {"", "finnhub"}:
            # allow explicit finnhub only for equities in streaming; others unsupported
            if req in {"binance"}:
                raise UpstreamUnavailable(f"equity_symbol_requires_finnhub:{sym}")
            if req == "yahoo-research":
                raise UpstreamUnavailable("research_source_disabled")
            raise UpstreamUnavailable(f"unsupported_stream_provider:{req}")
        return "finnhub"

    def search_symbols(self, query: str) -> list[dict[str, object]]:
        adapter = self.providers.get(self.quote_provider)
        if adapter is None or not hasattr(adapter, "search"):
            raise UpstreamUnavailable("symbol_search_unavailable")
        return adapter.search(query)  # type: ignore[attr-defined]

    def get_quote(self, raw_symbol: str) -> dict[str, object]:
        symbol = normalize_symbol(raw_symbol)
        adapter = self.providers.get(self.quote_provider)
        if adapter is None:
            raise UpstreamUnavailable("quote_provider_unavailable")
        try:
            quote = adapter.get_quote(symbol)
            return quote.to_dict()
        except ProviderError as exc:
            return {
                "symbol": symbol,
                "price": None,
                "currency": "USD",
                "asOfUtc": None,
                "status": exc.status,
                "source": adapter.source,
                "delayed": True,
                "reason": exc.reason,
            }

    def get_history(
        self,
        raw_symbol: str,
        interval: str,
        range_key: str | None = None,
        start: str | None = None,
        end: str | None = None,
        provider: str | None = None,
    ) -> dict[str, object]:
        symbol = normalize_symbol(raw_symbol)
        canon = (interval or "1d").strip().lower()
        if canon not in CANONICAL_INTERVALS:
            raise UpstreamUnavailable(f"unsupported_interval:{canon}")
        start_utc, end_utc = resolve_window(canon, range_key, start, end)
        start_iso = start_utc.strftime("%Y-%m-%dT%H:%M:%SZ")
        end_iso = end_utc.strftime("%Y-%m-%dT%H:%M:%SZ")

        def response(
            status: ProviderStatus,
            reason: str | None,
            source: str | None = None,
            used_provider: str | None = None,
            candles: list[dict[str, object]] | None = None,
            quality: QualityResult | None = None,
            attempts: list[dict[str, object]] | None = None,
        ) -> dict[str, object]:
            return {
                "symbol": symbol,
                "interval": canon,
                "range": range_key,
                "startUtc": start_iso,
                "endUtc": end_iso,
                "status": status,
                "reason": reason,
                "source": source,
                "provider": used_provider,
                "delayed": True,  # Phase 1 is EOD/intraday historical; no live streaming.
                "quality": (quality or QualityResult(status != "ok", reason)).to_dict(),
                "candles": candles or [],
                "attempts": attempts or [],
            }

        if provider:
            requested = provider.strip().lower()
            if requested not in self.providers:
                return response("unavailable", f"unknown_provider:{requested}")
            order = [requested]
        else:
            # Asset-class routing: crypto -> Binance; equities -> configured history order.
            # No silent substitution across asset classes.
            from .streaming.binance_symbols import is_crypto_symbol
            if is_crypto_symbol(symbol):
                order = ["binance"]
            else:
                order = [name for name in self.history_order if name != "binance"]

        capable = [name for name in order if canon in self._intervals_for(name)]
        if not capable:
            return response("unavailable", f"unsupported_interval:{canon}")

        attempts: list[dict[str, object]] = []
        for name in capable:
            adapter = self.providers[name]
            try:
                candles = adapter.get_history(symbol, canon, start_iso, end_iso)
            except ProviderError as exc:
                attempts.append({"provider": name, "status": exc.status, "reason": exc.reason})
                continue
            except Exception:
                attempts.append({"provider": name, "status": "unavailable", "reason": "request_failed"})
                continue

            quality = evaluate_quality(candles)
            if quality.is_degraded:
                attempts.append(
                    {"provider": name, "status": "insufficient_data", "reason": quality.reason}
                )
                continue

            return response(
                status="ok",
                reason=None,
                source=adapter.source,
                used_provider=name,
                candles=[bar.to_dict() for bar in candles],
                quality=quality,
                attempts=attempts,
            )

        first = attempts[0] if attempts else {"status": "unavailable", "reason": "no_provider_available"}
        status = str(first.get("status", "unavailable"))  # type: ignore[arg-type]
        reason = str(first.get("reason", "no_provider_available"))  # type: ignore[arg-type]
        return response(
            status=status if status in ("premium_required", "rate_limited", "invalid_api_key") else "insufficient_data",
            reason=reason,
            quality=QualityResult(True, reason),
            attempts=attempts,
        )
