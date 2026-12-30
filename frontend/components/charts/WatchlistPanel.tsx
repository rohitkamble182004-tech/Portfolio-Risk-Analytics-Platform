import React, { useEffect, useMemo, useState } from "react";
import { authApi } from "../../services/authApi";
import {
  IMarketHubClient,
  MarketApiClient,
  MarketQuote,
  MarketSymbolResult,
  SignalRMarketHub,
  marketApi,
} from "../../services/marketApi";
import { deriveBadgeState, deriveMarketSession } from "./chartTypes";

export interface WatchlistPanelProps {
  hub?: IMarketHubClient;
  api?: MarketApiClient;
  onSelectSymbol?: (symbol: string) => void;
  selectedSymbol?: string;
}

const DEFAULT_WATCHLIST = ["AAPL", "MSFT"];

function currentUserId(): string {
  const token = authApi.getToken();
  if (token) {
    try {
      const payload = JSON.parse(atob(token.split(".")[1] ?? ""));
      if (typeof payload?.sub === "string" && payload.sub) return payload.sub;
    } catch {
      // malformed token; fall through
    }
  }
  return "default";
}

function watchlistKey(): string {
  if (typeof window === "undefined") return "risklens_watchlist:default";
  return `risklens_watchlist:${currentUserId()}`;
}

export default function WatchlistPanel({ hub, api, onSelectSymbol, selectedSymbol }: WatchlistPanelProps) {
  const activeApi = useMemo(() => api ?? marketApi, [api]);
  const activeHub = useMemo(() => hub ?? new SignalRMarketHub(), [hub]);
  const [symbols, setSymbols] = useState<string[]>(DEFAULT_WATCHLIST);
  const [quotes, setQuotes] = useState<Record<string, MarketQuote>>({});
  const [query, setQuery] = useState("");
  const [results, setResults] = useState<MarketSymbolResult[]>([]);
  const [searchError, setSearchError] = useState<string | null>(null);
  const [hubState, setHubState] = useState<"connecting" | "connected" | "reconnecting" | "disconnected">("connecting");
  const session = deriveMarketSession(new Date());

  // Load this user's persisted watchlist.
  useEffect(() => {
    try {
      const raw = localStorage.getItem(watchlistKey());
      if (raw) {
        const parsed = JSON.parse(raw);
        if (Array.isArray(parsed) && parsed.every((s) => typeof s === "string")) setSymbols(parsed);
      }
    } catch {
      // ignore corrupt storage
    }
  }, []);

  useEffect(() => {
    try {
      localStorage.setItem(watchlistKey(), JSON.stringify(symbols));
    } catch {
      // storage unavailable
    }
  }, [symbols]);

  const loadQuotes = (list: string[]) => {
    list.forEach((symbol) => {
      void activeApi.getQuote(symbol)
        .then((quote) => setQuotes((prev) => ({ ...prev, [symbol]: quote })))
        .catch(() => setQuotes((prev) => ({ ...prev, [symbol]: { symbol, status: "unavailable", delayedFlag: true } })));
    });
  };

  useEffect(() => {
    loadQuotes(symbols);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [symbols, activeApi]);

  useEffect(() => {
    const offState = activeHub.onConnectionState(setHubState);
    const offTick = activeHub.onTick((tick) => {
      const symbol = String(tick?.symbol ?? "").toUpperCase();
      if (!symbol || !Number.isFinite(Number(tick?.price))) return;
      setQuotes((prev) => {
        const current = prev[symbol] ?? { symbol, delayedFlag: true };
        return {
          ...prev,
          [symbol]: {
            ...current,
            price: Number(tick.price),
            delayedFlag: Boolean(tick.delayedFlag ?? tick.delayed_flag ?? current.delayedFlag ?? true),
            source: tick.source ?? current.source,
          },
        };
      });
    });
    return () => { offState(); offTick(); };
  }, [activeHub]);

  const addSymbol = (symbol: string) => {
    const normalized = symbol.trim().toUpperCase();
    if (!normalized) return;
    setSymbols((prev) => (prev.includes(normalized) ? prev : [...prev, normalized]));
    setQuery("");
    setResults([]);
    onSelectSymbol?.(normalized);
  };

  const search = async () => {
    const q = query.trim();
    if (q.length < 1) return;
    try {
      setSearchError(null);
      const found = await activeApi.searchSymbols(q);
      setResults(found.slice(0, 12));
    } catch {
      setSearchError("symbol search unavailable");
      setResults([]);
    }
  };

  const anyDelayed = Object.values(quotes).some((q) => q.delayedFlag === true);
  const badge = deriveBadgeState(hubState, anyDelayed);

  return (
    <aside className="market-watchlist" aria-label="Watchlist">
      <div className="market-watchlist__header">
        <h3>Watchlist</h3>
        <span data-testid="watchlist-badge" className={`market-badge market-badge--${badge.toLowerCase()}`}>
          {badge}
        </span>
      </div>
      <div data-testid="watchlist-market-status" className="market-watchlist__session">
        {session.status.toUpperCase()} — {session.note}
      </div>

      <div className="market-watchlist__search">
        <input
          aria-label="Symbol search"
          placeholder="Search symbols…"
          value={query}
          onChange={(e) => setQuery(e.target.value)}
          onKeyDown={(e) => { if (e.key === "Enter") void search(); }}
        />
        <button type="button" onClick={() => void search()}>Search</button>
      </div>
      {searchError && <div className="market-watchlist__error">{searchError}</div>}
      {results.length > 0 && (
        <ul data-testid="symbol-search-results" className="market-watchlist__results">
          {results.map((r) => (
            <li key={r.symbol}>
              <button type="button" onClick={() => addSymbol(r.symbol)}>
                {r.symbol}{r.name ? ` — ${r.name}` : ""}
              </button>
            </li>
          ))}
        </ul>
      )}

      <ul data-testid="watchlist-items" className="market-watchlist__items">
        {symbols.map((symbol) => {
          const quote = quotes[symbol];
          const change = quote?.changePercent;
          return (
            <li key={symbol}>
              <button
                type="button"
                data-testid={`quote-${symbol}`}
                className={selectedSymbol === symbol ? "active" : ""}
                onClick={() => onSelectSymbol?.(symbol)}
              >
                <strong>{symbol}</strong>
                <span>
                  {Number.isFinite(quote?.price) ? quote?.price?.toFixed(2) : "—"}
                </span>
                <span className="market-watchlist__change">
                  {Number.isFinite(change) ? `${(change as number) >= 0 ? "+" : ""}${(change as number).toFixed(2)}%` : "—"}
                </span>
                {quote?.status !== "ok" && quote?.status !== undefined && <em>unavailable</em>}
                {quote?.delayedFlag && <small>delayed</small>}
              </button>
              <button
                type="button"
                aria-label={`Remove ${symbol}`}
                onClick={() => setSymbols((prev) => prev.filter((s) => s !== symbol))}
              >
                ×
              </button>
            </li>
          );
        })}
      </ul>
    </aside>
  );
}
