"""Binance symbol mapping.

Binance public market-data streams use lowercase pair names like `btcusdt@trade`.
RiskLens uses canonical uppercase symbols. For crypto we accept either:
- canonical pair symbol: BTCUSDT
- hyphenated pair: BTC-USD / BTC-USDT (mapped to BTCUSDT for the stream)

Honesty note: USDT is a stablecoin quote asset, NOT USD. We preserve the
requested canonical symbol on emitted ticks but document that USDT!=USD.
"""
from __future__ import annotations

_KNOWN_USDT_BASES = {
    "BTC", "ETH", "SOL", "BNB", "XRP", "ADA", "DOGE", "AVAX", "DOT", "MATIC",
    "LINK", "LTC", "BCH", "ATOM", "UNI", "ETC", "XLM", "APT", "ARB", "OP",
}


def is_crypto_symbol(symbol: str) -> bool:
    s = (symbol or "").strip().upper()
    if not s:
        return False
    if s.endswith("USDT") and len(s) > 4:
        return True
    if "-" in s:
        base, quote = s.rsplit("-", 1)
        return quote in {"USDT", "USD"} and bool(base)
    return False


def to_binance_stream_symbol(symbol: str) -> str:
    """Return Binance trade-stream pair (lowercase, e.g. btcusdt) for a canonical symbol."""
    s = (symbol or "").strip().upper()
    if "-" in s:
        base, quote = s.rsplit("-", 1)
        # BTC-USD is mapped to BTCUSDT on Binance; USDT!=USD (documented).
        if quote == "USD":
            quote = "USDT"
        return f"{base}{quote}".lower()
    if s.endswith("USDT"):
        return s.lower()
    return s.lower()


def from_binance_stream_symbol(binance_symbol: str) -> str:
    """Normalize Binance pair (BTCUSDT) to canonical uppercase symbol."""
    return (binance_symbol or "").strip().upper()


def canonical_crypto_symbol(symbol: str) -> str:
    """Normalize accepted crypto symbol forms to canonical uppercase.

    Canonical user-facing form is BASE-USD (e.g. BTC-USD) even though the
    Binance venue quote asset is USDT (USDT != USD). This keeps subscription keys,
    tick/candle symbols, Redis channels and hub groups consistent.
    """
    s = (symbol or "").strip().upper()
    if not s:
        return s
    if "-" in s:
        base, quote = s.rsplit("-", 1)
        if quote in {"USD", "USDT"}:
            return f"{base}-USD"
        return f"{base}-{quote}"
    if s.endswith("USDT") and len(s) > 4:
        base = s[:-4]
        return f"{base}-USD"
    return s


def venue_symbol(symbol: str) -> str:
    """Return the Binance venue symbol (e.g. BTCUSDT) for a canonical symbol."""
    s = (symbol or "").strip().upper()
    if "-" in s:
        base, quote = s.rsplit("-", 1)
        if quote == "USD":
            quote = "USDT"
        return f"{base}{quote}"
    return s


def quote_asset(symbol: str) -> str:
    """Return quote asset for the instrument. Binance crypto uses USDT (not USD)."""
    s = (symbol or "").strip().upper()
    if s.endswith("USDT") or s.endswith("-USD") or s.endswith("-USDT"):
        return "USDT"
    return "USD"
