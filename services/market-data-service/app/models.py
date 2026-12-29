"""Canonical market-data models shared by all provider adapters."""

from dataclasses import dataclass
from typing import Literal

ProviderStatus = Literal[
    "ok",
    "insufficient_data",
    "premium_required",
    "rate_limited",
    "invalid_api_key",
    "unavailable",
]


@dataclass(frozen=True)
class Candle:
    """UTC-normalized OHLCV bar: t (UTC ISO-8601), o, h, l, c, v."""

    t: str
    o: float
    h: float
    l: float
    c: float
    v: float

    def to_dict(self) -> dict[str, object]:
        return {"t": self.t, "o": self.o, "h": self.h, "l": self.l, "c": self.c, "v": self.v}


@dataclass(frozen=True)
class Quote:
    """Canonical quote. price=None when the upstream quote is unavailable."""

    symbol: str
    price: float | None
    currency: str
    as_of_utc: str | None
    status: ProviderStatus
    source: str
    delayed: bool = True
    reason: str | None = None

    def to_dict(self) -> dict[str, object]:
        return {
            "symbol": self.symbol,
            "price": self.price,
            "currency": self.currency,
            "asOfUtc": self.as_of_utc,
            "status": self.status,
            "source": self.source,
            "delayed": self.delayed,
            "reason": self.reason,
        }


class ProviderError(Exception):
    """Structured upstream failure; never fabricates a series or price."""

    def __init__(self, status: ProviderStatus, reason: str) -> None:
        super().__init__(reason)
        self.status = status
        self.reason = reason


class PremiumRequired(ProviderError):
    def __init__(self, reason: str = "premium_required") -> None:
        super().__init__("premium_required", reason)


class RateLimited(ProviderError):
    def __init__(self, reason: str = "rate_limited") -> None:
        super().__init__("rate_limited", reason)


class InvalidApiKey(ProviderError):
    def __init__(self, reason: str = "invalid_api_key") -> None:
        super().__init__("invalid_api_key", reason)


class UpstreamUnavailable(ProviderError):
    def __init__(self, reason: str = "unavailable") -> None:
        super().__init__("unavailable", reason)
