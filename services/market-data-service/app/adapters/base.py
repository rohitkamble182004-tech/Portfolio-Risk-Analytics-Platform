"""ProviderAdapter protocol and shared HTTP response classification."""

from __future__ import annotations

import json
from typing import Protocol, runtime_checkable

import httpx

from ..models import (
    Candle,
    InvalidApiKey,
    PremiumRequired,
    Quote,
    RateLimited,
    UpstreamUnavailable,
)


@runtime_checkable
class ProviderAdapter(Protocol):
    """Canonical provider contract: all timestamps UTC-normalized, no fabricated values."""

    name: str
    source: str
    research_only: bool

    def get_history(
        self, symbol: str, interval: str, start: str, end: str
    ) -> list[Candle]: ...

    def get_quote(self, symbol: str) -> Quote: ...


def classify_http_status(
    response: httpx.Response, provider: str, premium_on_403: bool = True
) -> None:
    """Map upstream HTTP status/bodies to explicit provider errors without leaking secrets."""
    status = response.status_code
    if status == 401:
        raise InvalidApiKey(f"{provider}_invalid_api_key")
    if status == 403:
        if premium_on_403:
            raise PremiumRequired(f"{provider}_candles_premium_required")
        raise InvalidApiKey(f"{provider}_http_403_forbidden")
    if status == 429:
        raise RateLimited(f"{provider}_rate_limited")
    if not response.is_success:
        raise UpstreamUnavailable(f"{provider}_http_{status}")


def parse_json(response: httpx.Response, provider: str) -> dict[str, object]:
    try:
        payload = response.json()
    except (ValueError, json.JSONDecodeError) as exc:
        raise UpstreamUnavailable(f"{provider}_invalid_payload") from exc
    if not isinstance(payload, dict):
        raise UpstreamUnavailable(f"{provider}_invalid_payload")
    return payload
