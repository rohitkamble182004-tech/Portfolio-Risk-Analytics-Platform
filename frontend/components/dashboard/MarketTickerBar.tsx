import React from "react";

/* ─── Market summary ticker ─────────────────────────────────────────────── */
export const MARKET_TICKERS = [
  { label: "S&P 500", val: "5,847.22", delta: +0.43 },
  { label: "NASDAQ", val: "19,214.10", delta: +0.71 },
  { label: "10Y UST", val: "4.42%", delta: -0.03 },
  { label: "VIX", val: "14.82", delta: -1.24 },
  { label: "Gold", val: "$3,118", delta: +0.22 },
  { label: "BTC", val: "$103,420", delta: +2.14 },
];

export function MarketTickerBar() {
  return (
    <div className="ticker-bar">
      <div className="ticker-bar__inner">
        <div className="ticker-bar__item" style={{ opacity: 0.75 }}>
          <span className="ticker-bar__label" style={{ fontWeight: 600 }}>Market snapshot</span>
          <span className="ticker-bar__val" style={{ fontSize: 12 }}>Demo (not live)</span>
        </div>
        {MARKET_TICKERS.map((t) => (
          <div key={t.label} className="ticker-bar__item" style={{ opacity: 0.75 }}>
            <span className="ticker-bar__label">{t.label}</span>
            <span className="ticker-bar__val">{t.val}</span>
            <span
              className="ticker-bar__delta"
              style={{ color: t.delta >= 0 ? "var(--green-bright)" : "var(--red-bright)" }}
            >
              {t.delta >= 0 ? "+" : ""}{t.delta}%
            </span>
          </div>
        ))}
      </div>
    </div>
  );
}