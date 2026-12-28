import React, { useEffect, useState } from "react";
import { apiClient } from "../../services/apiClient";

type Quote = {
  symbol: string;
  price: number | null;
  currency?: string;
  dataStatus?: string;
  delayed?: boolean;
  provider?: string;
  available?: boolean;
};

const SYMBOLS = ["SPY", "QQQ", "AAPL", "MSFT", "NVDA"];

export function MarketTickerBar() {
  const [quotes, setQuotes] = useState<Quote[]>([]);
  const [status, setStatus] = useState<"loading" | "ok" | "error">("loading");

  useEffect(() => {
    let cancelled = false;
    (async () => {
      try {
        const res = await apiClient.get<{ quotes: Quote[]; delayed?: boolean; source?: string }>(
          `/market/quotes?symbols=${encodeURIComponent(SYMBOLS.join(","))}`
        );
        if (!cancelled) {
          setQuotes(Array.isArray(res.quotes) ? res.quotes : []);
          setStatus("ok");
        }
      } catch {
        if (!cancelled) setStatus("error");
      }
    })();
    return () => { cancelled = true; };
  }, []);

  return (
    <div className="ticker-bar">
      <div className="ticker-bar__inner">
        <div className="ticker-bar__item">
          <span className="ticker-bar__label" style={{ fontWeight: 600 }}>Market quotes</span>
          <span className="ticker-bar__val" style={{ fontSize: 12 }}>
            {status === "loading" ? "Loading…" : "Delayed · Finnhub"}
          </span>
        </div>
        {SYMBOLS.map((sym) => {
          const q = quotes.find((x) => x.symbol === sym);
          const available = q?.available && typeof q?.price === "number";
          return (
            <div key={sym} className="ticker-bar__item" style={{ opacity: available ? 1 : 0.7 }}>
              <span className="ticker-bar__label">{sym}</span>
              <span className="ticker-bar__val">
                {status === "loading" ? "…" : available ? `$${Number(q!.price).toFixed(2)}` : "Unavailable"}
              </span>
              <span className="ticker-bar__delta" style={{ color: "var(--text-secondary,#57606a)", fontSize: 11 }}>
                {available ? "delayed" : (status === "error" ? "unavailable" : "—")}
              </span>
            </div>
          );
        })}
      </div>
    </div>
  );
}
